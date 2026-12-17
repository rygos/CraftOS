using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.Postgres;
using CraftOS.Sales.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Sales.Infrastructure;

public sealed class GaebDrafts(SalesDbContext db, ITenantGate gate, QuoteComposer composer, TimeProvider clock)
    : IGaebDrafts
{
    private async Task<T> Scope<T>(Guid tenant, Guid company, string operation, Func<ModuleActor, Task<T>> action,
        CancellationToken ct, bool write = false)
    {
        await composer.CheckCompany(tenant, company, ct);
        return await db.RunScoped(gate, tenant, operation,
            actor => actor.Companies.Any(c => c.Id == company) && actor.Can("sales.quotes.read")
                && actor.Can("sales.gaeb.read") && actor.Can(operation),
            async actor =>
            {
                await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                if (write)
                {
                    var scope = $"{tenant:N}/{company:N}";
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.sales.gaeb'), hashtext({scope}))", ct);
                }
                return await action(actor);
            }, ct, IsolationLevel.ReadCommitted);
    }

    private IQueryable<GaebRevision> Rows(Guid tenant, Guid company) => db.Set<GaebRevision>().AsNoTracking()
        .Where(r => r.TenantId == tenant && r.CompanyId == company);

    private static GaebDraft Open(GaebRevision row) =>
        new(row.Id, row.Revision, row.SourceDigest, JsonSerializer.Deserialize<GaebDocument>(row.Content)
            ?? throw Unavailable(), row.Reason, row.ActorId, row.OccurredAt);

    private async Task<GaebDraft> Find(Guid tenant, Guid company, Guid id, long revision, CancellationToken ct) =>
        Open(await Rows(tenant, company).SingleOrDefaultAsync(r => r.Id == id && r.Revision == revision, ct)
            ?? throw Missing());

    public Task<GaebPage> List(Guid tenantId, Guid companyId, Guid? after, CancellationToken ct) =>
        Scope(tenantId, companyId, "sales.gaeb.read", async actor =>
        {
            var rows = Rows(tenantId, companyId);
            var items = await rows.Where(r => (after == null || r.Id.CompareTo(after.Value) < 0)
                    && !rows.Any(next => next.Id == r.Id && next.Revision > r.Revision))
                .OrderByDescending(r => r.Id).Take(26)
                .Select(r => new GaebEntry(r.Id, r.Revision, r.Title, r.Phase, r.Version, r.Positions, r.OccurredAt))
                .ToArrayAsync(ct);
            return new GaebPage(actor.Can("sales.gaeb.import"), actor.Can("sales.gaeb.export"),
                items.Take(25).ToArray(), items.Length > 25 ? items[24].Id : null);
        }, ct);

    public Task<GaebDraft> Read(Guid tenantId, Guid companyId, Guid id, long revision, CancellationToken ct) =>
        Scope(tenantId, companyId, "sales.gaeb.read", _ => Find(tenantId, companyId, id, revision, ct), ct);

    public Task<GaebInspection> Inspect(Guid tenantId, GaebSource source, CancellationToken ct) =>
        Scope(tenantId, source.CompanyId, "sales.gaeb.import", _ => Task.FromResult(GaebXml.Inspect(source.File)), ct);

    public Task<GaebDraft> Import(Guid tenantId, ImportGaeb input, CancellationToken ct) =>
        Scope(tenantId, input.CompanyId, "sales.gaeb.import", async actor =>
        {
            if (input.RequestId == Guid.Empty || input.Digest is not { Length: 64 }) throw Invalid();
            var preview = GaebXml.Inspect(input.File);
            if (preview.Document == null || preview.Digest == null) throw Invalid();
            if (preview.Digest != input.Digest) throw Conflict();
            var prior = await Prior(actor, input.CompanyId, input.RequestId, preview.Digest, ct);
            return prior ?? await Store(actor, input.CompanyId, input.RequestId, preview.Digest,
                Guid.CreateVersion7(), 1, preview.Digest, preview.Document, null, ct);
        }, ct, write: true);

    public Task<GaebDraft> Revise(Guid tenantId, Guid id, ReviseGaeb input, CancellationToken ct) =>
        Scope(tenantId, input.CompanyId, "sales.gaeb.import", async actor =>
        {
            var reason = input.Reason?.Trim();
            if (input.RequestId == Guid.Empty || input.Revision < 1 || string.IsNullOrEmpty(reason) ||
                reason.Length > 240 || reason.Any(char.IsControl)) throw Invalid();
            var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { id, input })));
            var prior = await Prior(actor, input.CompanyId, input.RequestId, digest, ct);
            if (prior != null) return prior;
            var latest = await Rows(tenantId, input.CompanyId).Where(r => r.Id == id)
                .OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct) ?? throw Missing();
            if (latest.Revision != input.Revision) throw Conflict();
            var document = GaebXml.Change(Open(latest).Document, input.Changes);
            return await Store(actor, input.CompanyId, input.RequestId, digest, id, latest.Revision + 1,
                latest.SourceDigest, document, reason, ct);
        }, ct, write: true);

    public Task<byte[]> Export(Guid tenantId, Guid companyId, Guid id, long revision, int phase, CancellationToken ct) =>
        Scope(tenantId, companyId, "sales.gaeb.export", async _ =>
            GaebXml.Write((await Find(tenantId, companyId, id, revision, ct)).Document, phase), ct);

    private async Task<GaebDraft?> Prior(ModuleActor actor, Guid company, Guid request, string digest,
        CancellationToken ct)
    {
        var row = await Rows(actor.TenantId, company).SingleOrDefaultAsync(r =>
            r.RequestId == request && r.ActorId == actor.UserId, ct);
        return row == null ? null : row.RequestDigest == digest ? Open(row) : throw Conflict();
    }

    private async Task<GaebDraft> Store(ModuleActor actor, Guid company, Guid request, string digest,
        Guid id, long revision, string sourceDigest, GaebDocument document, string? reason, CancellationToken ct)
    {
        var time = clock.GetUtcNow().UtcDateTime;
        var row = new GaebRevision(actor.TenantId, company, id, revision, revision == 1 ? null : revision - 1,
            document.Title, document.Phase, document.Version, document.Lines.Count(l => l.Quantity != null),
            request, digest, sourceDigest, JsonSerializer.Serialize(document), reason, actor.UserId,
            time.AddTicks(-(time.Ticks % 10)));
        db.Add(row);
        await db.SaveChangesAsync(ct);
        return Open(row);
    }
}
