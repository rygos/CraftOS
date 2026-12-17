using System.Data;
using System.Text.Json;
using CraftOS.Sales.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Sales.Infrastructure;

public sealed class PortalQuoteService(SalesDbContext db, IQuotePrincipal principal, IQuoteSeal seal,
    IQuotePrinter printer, TimeProvider clock) : IPortalQuotes
{
    public Task<PortalQuotePage> List(Guid tenantId, Guid? after, CancellationToken ct) =>
        Session<PortalQuotePage>(tenantId, async (offers, _) =>
        {
            if (after.HasValue) offers = offers.Where(q => q.Id.CompareTo(after.Value) < 0);
            var results = await offers.OrderByDescending(q => q.Id).Take(26)
                .Select(q => new PortalQuoteRow(q.Id, q.Title, q.Company, q.Revision, q.ValidUntil,
                    q.Decision != null && q.Decision.State == "accepted")).ToArrayAsync(ct);
            return new(results.Take(25).ToArray(), results.Length > 25 ? results[24].ReleaseId : null);
        }, ct);

    public Task<PortalQuote> Read(Guid tenantId, Guid releaseId, CancellationToken ct) =>
        Session(tenantId, async (offers, _) => QuoteEvidence.Open(await Find(offers, releaseId, ct)), ct);

    public Task<AcceptanceProof> Accept(Guid tenantId, Guid releaseId, AcceptQuote input, CancellationToken ct) =>
        Session<AcceptanceProof>(tenantId, async (offers, user) =>
        {
            var row = await Find(offers, releaseId, ct);
            var publication = QuoteEvidence.Open(row);
            var proof = QuoteApprovalRules.Sign(tenantId, row.CompanyId, row.CustomerId, user, publication, input,
                QuoteEvidence.Timestamp(clock));
            var evidence = new AcceptanceProof(publication.Offer, proof);
            // An unsupported glyph or a layout that exceeds the page limit must not leave a final decision.
            _ = printer.Create(evidence);
            var ciphertext = seal.Protect(tenantId, row.Id, user, JsonSerializer.Serialize(proof));
            db.Add(new QuoteDecision(tenantId, row.Id, row.CompanyId, user, "accepted", user,
                proof.AcceptedAt, null, ciphertext));
            await db.SaveChangesAsync(ct);
            return evidence;
        }, ct);

    public Task<AcceptanceProof> Evidence(Guid tenantId, Guid releaseId, CancellationToken ct) =>
        Session(tenantId, async (offers, _) => QuoteEvidence.Verify(await Find(offers, releaseId, ct), seal), ct);

    private static async Task<QuoteRelease> Find(IQueryable<QuoteRelease> offers, Guid id, CancellationToken ct) =>
        await offers.Include(q => q.Decision).SingleOrDefaultAsync(q => q.Id == id, ct) ?? throw Missing();

    private async Task<T> Session<T>(Guid tenant, Func<IQueryable<QuoteRelease>, Guid, Task<T>> action,
        CancellationToken ct)
    {
        var user = principal.SessionUser;
        if (tenant == Guid.Empty || user == Guid.Empty) throw Forbidden();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        try
        {
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.tenant_id', {tenant.ToString()}, true),
                       set_config('craftos.actor_id', {user.ToString()}, true),
                       set_config('craftos.operation', 'sales.quote.portal', true)
                """, ct);
            var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            var offers = db.Set<QuoteRelease>().AsNoTracking().Where(q => q.TenantId == tenant && q.UserId == user &&
                (q.Decision == null ? q.Issued <= today && q.ValidUntil >= today : q.Decision.State == "accepted"));
            var result = await action(offers, user);
            await tx.CommitAsync(ct);
            return result;
        }
        catch (Exception e) when (e.GetBaseException() is PostgresException { SqlState: "23505" or "40001" or "40P01" })
        {
            throw Conflict();
        }
        finally { db.ChangeTracker.Clear(); }
    }
}
