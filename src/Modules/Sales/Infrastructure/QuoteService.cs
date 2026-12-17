using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.Postgres;
using CraftOS.Sales.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Sales.Infrastructure;

public sealed class QuoteService(SalesDbContext db, ITenantGate gate, QuoteComposer composer) : IQuotes
{
    private static QuoteRights Rights(ModuleActor a) =>
        new(a.Can("sales.quotes.compose") && a.Can("documents.templates.print"),
            a.Can("sales.quotes.print") && a.Can("documents.templates.print"),
            a.Can("catalog.products.read") && a.Can("catalog.assemblies.read"),
            a.Can("sales.estimates.read"));

    private Task<T> Scope<T>(Guid tenant, Guid company, string operation, Func<ModuleActor, Task<T>> action,
        CancellationToken ct, IsolationLevel isolation = IsolationLevel.ReadCommitted) =>
        db.RunScoped(gate, tenant, operation, a => a.Can("sales.quotes.read") && a.Can("crm.customers.read")
            && a.Can("crm.addresses.read") && a.Can("documents.templates.read") && (operation switch
            {
                "sales.quote.read" => true,
                "sales.quote.edit" => Rights(a).Compose,
                "sales.quote.print" => Rights(a).Print,
                _ => false
            }), async actor =>
            {
                await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                return await action(actor);
            }, ct, isolation);

    private IQueryable<QuoteRecord> Records(Guid tenant, Guid company) =>
        db.Set<QuoteRecord>().AsNoTracking().Where(q => q.TenantId == tenant && q.CompanyId == company);

    private static QuoteView Decode(QuoteRecord row) =>
        JsonSerializer.Deserialize<QuoteView>(row.Content) ?? throw Unavailable();

    private static QuoteView Restore(QuoteRecord row, QuoteRights rights)
    {
        var quote = Decode(row);
        if (rights.Assemblies && rights.Estimates) return quote;
        return quote with
        {
            Variants = quote.Variants.Select(v => v with
            {
                Items = v.Items.Select(line => line with
                {
                    Assembly = rights.Assemblies ? line.Assembly : null,
                    EstimateId = rights.Estimates ? line.EstimateId : null
                }).ToArray()
            }).ToArray()
        };
    }

    private async Task<QuoteView?> Prior(Guid tenant, Guid company, Guid request, ModuleActor actor,
        string digest, CancellationToken ct)
    {
        var row = await Records(tenant, company).SingleOrDefaultAsync(q =>
            q.RequestId == request && q.ActorId == actor.UserId, ct);
        if (row is null) return null;
        if (row.Digest != digest) throw Conflict();
        if (row.ParentRevision is not null)
        {
            var revision = Decode(row);
            if (!CanCopy(revision, actor)) throw Forbidden();
            return revision;
        }
        return Restore(row, Rights(actor));
    }

    private IQueryable<QuoteRecord> Latest(Guid tenantId, Guid companyId)
    {
        var records = Records(tenantId, companyId);
        return records.Where(q => !records.Any(v => v.Id == q.Id && v.Revision > q.Revision));
    }

    public async Task<QuoteOverview> Overview(Guid tenantId, Guid companyId, DateOnly through, CancellationToken ct)
    {
        if (through.Year is < 1900 or > 9998) throw Invalid();
        await composer.CheckCompany(tenantId, companyId, ct);
        var from = new DateOnly(through.Year, through.Month, 1).AddMonths(-11);
        var until = through.AddDays(6);
        return await Scope(tenantId, companyId, "sales.quote.read", async _ =>
        {
            var latest = Latest(tenantId, companyId);
            var counts = await latest.GroupBy(q => 1).Select(rows => new
            {
                Total = rows.Count(),
                Active = rows.Count(q => q.Issued <= through && q.ValidUntil >= through),
                Expiring = rows.Count(q => q.Issued <= through && q.ValidUntil >= through && q.ValidUntil <= until)
            }).SingleOrDefaultAsync(ct);
            if (counts == null) return new QuoteOverview(0, 0, 0, [], []);
            var days = await latest.Where(q => q.Issued >= from && q.Issued <= through)
                .GroupBy(q => q.Issued).OrderBy(g => g.Key)
                .Select(g => new QuoteDay(g.Key, g.Count())).ToArrayAsync(ct);
            var recent = await latest.OrderByDescending(q => q.OccurredAt).ThenByDescending(q => q.Id)
                .Take(5).Select(q => new QuoteRow(q.Id, q.Revision, q.Title, q.Issued, q.ValidUntil, q.Currency))
                .ToArrayAsync(ct);
            return new QuoteOverview(counts.Total, counts.Active, counts.Expiring, days, recent);
        }, ct, IsolationLevel.RepeatableRead);
    }

    public async Task<QuotePage> List(Guid tenantId, Guid companyId, Guid? after, CancellationToken ct)
    {
        await composer.CheckCompany(tenantId, companyId, ct);
        return await Scope(tenantId, companyId, "sales.quote.read", async actor =>
        {
            var rows = await Latest(tenantId, companyId).Where(q => after == null || q.Id.CompareTo(after.Value) < 0)
                .OrderByDescending(q => q.Id).Take(26)
                .Select(q => new QuoteRow(q.Id, q.Revision, q.Title, q.Issued, q.ValidUntil, q.Currency)).ToArrayAsync(ct);
            return new QuotePage(Rights(actor), rows.Take(25).ToArray(), rows.Length > 25 ? rows[24].Id : null);
        }, ct);
    }

    public async Task<QuoteView> Create(Guid tenantId, NewQuote input, CancellationToken ct)
    {
        await composer.CheckCompany(tenantId, input.CompanyId, ct);
        var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        var (actor, prior) = await Scope(tenantId, input.CompanyId, "sales.quote.edit", async current =>
            (current, await Prior(tenantId, input.CompanyId, input.RequestId, current, digest, ct)), ct);
        if (prior != null) return await composer.Authorized(tenantId, prior, ct);
        var quote = await composer.Compose(tenantId, actor.UserId, input, ct);
        return await Append(tenantId, quote, actor, input.RequestId, digest, ct);
    }

    private async Task<QuoteView> Append(Guid tenant, QuoteView quote, ModuleActor actor, Guid request,
        string digest, CancellationToken ct, long? parent = null, string? reason = null)
    {
        var content = JsonSerializer.Serialize(quote);
        if (content.Length > 2097152) throw Invalid();
        var company = quote.CompanyId;
        var saved = await Scope(tenant, company, "sales.quote.edit", async current =>
        {
            if (actor.UserId != current.UserId || actor.MembershipId != current.MembershipId)
                throw Forbidden();
            if (!CanCopy(quote, current)) throw Forbidden();
            var existing = await Prior(tenant, company, request, current, digest, ct);
            if (existing != null) return existing;
            if (parent.HasValue && await Records(tenant, company).Where(q => q.Id == quote.Id)
                    .MaxAsync(q => (long?)q.Revision, ct) != parent)
                throw Conflict();
            db.Add(new QuoteRecord(tenant, company, quote.Id, quote.Revision, quote.Customer.Id,
                quote.German.Title, quote.Issued, quote.ValidUntil, quote.Currency, current.UserId,
                request, digest, content, quote.OccurredAt, parent, reason));
            await db.SaveChangesAsync(ct);
            return quote;
        }, ct, IsolationLevel.Serializable);
        return await composer.Authorized(tenant, saved, ct);
    }

    public async Task<QuoteHistory> History(Guid tenantId, Guid companyId, Guid id, long? before,
        CancellationToken ct)
    {
        if (before is <= 0) throw Invalid();
        await composer.CheckCompany(tenantId, companyId, ct);
        var (head, page) = await Scope(tenantId, companyId, "sales.quote.read", async actor =>
        {
            var versions = Records(tenantId, companyId).Where(q => q.Id == id);
            var current = await versions.OrderByDescending(q => q.Revision).FirstOrDefaultAsync(ct) ?? throw Missing();
            var items = await versions.Where(q => before == null || q.Revision < before)
                .OrderByDescending(q => q.Revision).Take(26).Select(q =>
                    new QuoteHistoryEntry(q.Revision, q.ParentRevision, q.Reason, q.Title, q.Issued, q.ValidUntil,
                        q.ActorId, q.OccurredAt)).ToArrayAsync(ct);
            var head = Decode(current);
            return (head, new QuoteHistory(current.Revision, CanCopy(head, actor), items.Take(25).ToArray(),
                items.Length > 25 ? items[24].Revision : null));
        }, ct, IsolationLevel.RepeatableRead);
        await composer.Authorized(tenantId, head, ct);
        return page;
    }

    private static bool CanCopy(QuoteView source, ModuleActor actor)
    {
        var rights = Rights(actor);
        return rights.Compose && source.Variants.SelectMany(v => v.Items).All(item =>
            (item.Assembly == null || rights.Assemblies) && (item.EstimateId == null || rights.Estimates));
    }

    public async Task<QuoteView> Revise(Guid tenantId, Guid id, ReviseQuote input, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.BaseRevision < 1 || id == Guid.Empty) throw Invalid();
        var company = input.CompanyId;
        await composer.CheckCompany(tenantId, company, ct);
        var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { id, input })));
        var (actor, source, replay) = await Scope(tenantId, company, "sales.quote.edit", async current =>
        {
            var saved = await Prior(tenantId, company, input.RequestId, current, digest, ct);
            if (saved != null) return (current, saved, true);
            var row = await Records(tenantId, company).Where(q => q.Id == id)
                .OrderByDescending(q => q.Revision).FirstOrDefaultAsync(ct) ?? throw Missing();
            if (row.Revision != input.BaseRevision) throw Conflict();
            var original = Decode(row);
            if (!CanCopy(original, current)) throw Forbidden();
            return (current, original, false);
        }, ct, IsolationLevel.RepeatableRead);
        if (replay) return await composer.Authorized(tenantId, source, ct);
        var next = await composer.Revise(tenantId, actor.UserId, source, input, ct);
        return await Append(tenantId, next, actor, input.RequestId, digest, ct, source.Revision,
            CostMath.Label(input.Reason, 240));
    }

    private async Task<QuoteView> Find(Guid tenant, Guid company, Guid id, long revision, string operation,
        CancellationToken ct)
    {
        await composer.CheckCompany(tenant, company, ct);
        var record = await Scope(tenant, company, operation, async actor =>
            Restore(await Records(tenant, company).SingleOrDefaultAsync(q => q.Id == id && q.Revision == revision, ct)
                ?? throw Missing(), Rights(actor)), ct);
        return await composer.Authorized(tenant, record, ct);
    }

    public Task<QuoteView> Read(Guid tenantId, Guid companyId, Guid id, long revision, CancellationToken ct) =>
        Find(tenantId, companyId, id, revision, "sales.quote.read", ct);

    public async Task<QuotePrint> Select(Guid tenantId, Guid id, SelectQuote input, CancellationToken ct) =>
        QuoteRules.Select(await Read(tenantId, input.CompanyId, id, input.Revision, ct), input, false);

    public async Task<QuotePrint> Document(Guid tenantId, Guid companyId, Guid id, long revision,
        Guid variantId, string language, CancellationToken ct) =>
        QuoteRules.Select(await Find(tenantId, companyId, id, revision, "sales.quote.print", ct),
            new(companyId, revision, variantId, null, language), true);
}
