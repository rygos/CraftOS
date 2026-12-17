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

    private static QuoteView Restore(QuoteRecord row, QuoteRights rights)
    {
        var quote = JsonSerializer.Deserialize<QuoteView>(row.Content) ?? throw Unavailable();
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

    private async Task<QuoteView?> Prior(Guid tenant, NewQuote input, ModuleActor actor, string digest, CancellationToken ct)
    {
        var row = await Records(tenant, input.CompanyId).SingleOrDefaultAsync(q =>
            q.RequestId == input.RequestId && q.ActorId == actor.UserId, ct);
        if (row is null) return null;
        return row.Digest == digest ? Restore(row, Rights(actor)) : throw Conflict();
    }

    public async Task<QuotePage> List(Guid tenantId, Guid companyId, Guid? after, CancellationToken ct)
    {
        await composer.CheckCompany(tenantId, companyId, ct);
        return await Scope(tenantId, companyId, "sales.quote.read", async actor =>
        {
            var rows = await Records(tenantId, companyId).Where(q => after == null || q.Id.CompareTo(after.Value) < 0)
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
            (current, await Prior(tenantId, input, current, digest, ct)), ct);
        if (prior != null) return await composer.Authorized(tenantId, prior, ct);
        var quote = await composer.Compose(tenantId, actor.UserId, input, ct);
        var content = JsonSerializer.Serialize(quote);
        if (content.Length > 2097152) throw Invalid();
        var saved = await Scope(tenantId, input.CompanyId, "sales.quote.edit", async current =>
        {
            var rights = Rights(current);
            if (actor.UserId != current.UserId || actor.MembershipId != current.MembershipId ||
                quote.Variants.SelectMany(v => v.Items).Any(item =>
                    item.Assembly != null && !rights.Assemblies || item.EstimateId != null && !rights.Estimates))
                throw Forbidden();
            var existing = await Prior(tenantId, input, current, digest, ct);
            if (existing != null) return existing;
            db.Add(new QuoteRecord(tenantId, input.CompanyId, quote.Id, quote.Revision, input.CustomerId,
                quote.German.Title, quote.Issued, quote.ValidUntil, quote.Currency, current.UserId,
                input.RequestId, digest, content, quote.OccurredAt));
            await db.SaveChangesAsync(ct);
            return quote;
        }, ct, IsolationLevel.Serializable);
        return await composer.Authorized(tenantId, saved, ct);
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
