using System.Data;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.Sales.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Sales.Infrastructure;

public sealed partial class QuoteService
{
    private IQueryable<QuoteRelease> Releases(Guid tenant, Guid company, Guid quote, long revision) =>
        db.Set<QuoteRelease>().AsNoTracking().Where(r => r.TenantId == tenant && r.CompanyId == company &&
            r.QuoteId == quote && r.Revision == revision);

    private Task<long?> AcceptedRevision(Guid tenant, Guid company, Guid quote, CancellationToken ct) =>
        db.Set<QuoteRelease>().AsNoTracking().Where(r => r.TenantId == tenant && r.CompanyId == company &&
            r.QuoteId == quote && r.Decision != null && r.Decision.State == "accepted")
            .Select(r => (long?)r.Revision).SingleOrDefaultAsync(ct);

    private async Task<bool> CanAppend(Guid tenant, Guid company, Guid quote, long revision,
        bool internalFollowUp, CancellationToken ct)
    {
        var state = await Releases(tenant, company, quote, revision)
            .Select(r => r.Decision == null ? "released" : r.Decision.State).SingleOrDefaultAsync(ct);
        return internalFollowUp ? state == "accepted" : state is null or "withdrawn";
    }

    private IQueryable<QuoteRow> Rows(IQueryable<QuoteRecord> source) =>
        source.Select(q => new QuoteRow(q.Id, q.Revision, q.Title, q.Issued, q.ValidUntil, q.Currency,
            db.Set<QuoteRelease>().Where(r => r.TenantId == q.TenantId && r.CompanyId == q.CompanyId &&
                r.QuoteId == q.Id && r.Revision == q.Revision)
                .Select(r => r.Decision == null ? "released" : r.Decision.State).FirstOrDefault() ?? "draft",
            db.Set<QuoteRelease>().Where(r => r.TenantId == q.TenantId && r.CompanyId == q.CompanyId &&
                r.QuoteId == q.Id && r.Revision < q.Revision && r.Decision != null && r.Decision.State == "accepted")
                .Select(r => (long?)r.Revision).FirstOrDefault()));

    private async Task<ApprovalState> Inspect(Guid tenant, Guid company, Guid id, long revision,
        ModuleActor actor, CancellationToken ct)
    {
        var series = Records(tenant, company).Where(q => q.Id == id);
        var dates = await series.Where(q => q.Revision == revision)
            .Select(q => new { q.Issued, q.ValidUntil }).SingleOrDefaultAsync(ct) ?? throw Missing();
        var latest = await series.MaxAsync(q => q.Revision, ct);
        var release = await Releases(tenant, company, id, revision).Include(r => r.Decision).SingleOrDefaultAsync(ct);
        var decision = release?.Decision;
        var state = decision?.State ?? (release is null ? "draft" : "released");
        var rights = Rights(actor);
        var accepted = await AcceptedRevision(tenant, company, id, ct);
        var details = release != null && rights.Release ? new ReleaseDetails(release.Id, release.UserId,
            release.Language, release.ActorId, release.OccurredAt, release.Reason,
            state == "withdrawn" ? decision!.ActorId : null, state == "withdrawn" ? decision!.OccurredAt : null,
            decision?.Reason) : null;
        return new(tenant, state, latest, latest == revision && release is null && accepted == null &&
                rights.Release && rights.Print &&
                QuoteApprovalRules.InTerm(dates.Issued, dates.ValidUntil, clock.GetUtcNow().UtcDateTime),
            rights.Release && state == "released" && release!.UserId != actor.UserId,
            rights.Proof && state == "accepted", details, accepted, rights.Orders && state == "accepted");
    }

    public async Task<ApprovalState> Status(Guid tenantId, Guid companyId, Guid id, long revision, CancellationToken ct)
    {
        await composer.CheckCompany(tenantId, companyId, ct);
        return await Scope(tenantId, companyId, "sales.quote.read",
            actor => Inspect(tenantId, companyId, id, revision, actor, ct), ct, IsolationLevel.RepeatableRead);
    }

    public async Task<ApprovalState> Release(Guid tenantId, Guid id, ReleaseQuote input, CancellationToken ct)
    {
        var company = input.CompanyId;
        var reason = CostMath.Label(input.Reason, 240);
        if (input.UserId == Guid.Empty || input.Revision < 1) throw Invalid();
        var quote = await Find(tenantId, company, id, input.Revision, "sales.quote.release", ct);
        await composer.CheckCustomer(tenantId, quote.Customer, ct);
        if (!await principal.IsEnabled(input.UserId, ct)) throw Missing();
        return await Scope(tenantId, company, "sales.quote.release", async actor =>
        {
            if (input.UserId == actor.UserId || input.UserId == quote.ActorId) throw Invalid();
            var latest = await Records(tenantId, company).Where(q => q.Id == id).MaxAsync(q => q.Revision, ct);
            if (latest != input.Revision || await Releases(tenantId, company, id, latest).AnyAsync(ct) ||
                await AcceptedRevision(tenantId, company, id, ct) != null)
                throw Conflict();
            var now = QuoteEvidence.Timestamp(clock);
            var offer = QuoteApprovalRules.Publish(quote, input, now);
            var content = JsonSerializer.Serialize(offer);
            if (content.Length > 2097152) throw Invalid();
            db.Add(new QuoteRelease(tenantId, Guid.CreateVersion7(), company, id, latest, quote.Customer.Id,
                input.UserId, actor.UserId, now, reason, offer.Language, offer.Title, offer.Company,
                offer.Issued, offer.ValidUntil, content, QuoteEvidence.Digest(content)));
            await db.SaveChangesAsync(ct);
            return await Inspect(tenantId, company, id, latest, actor, ct);
        }, ct, IsolationLevel.Serializable);
    }

    public async Task<ApprovalState> Withdraw(Guid tenantId, Guid id, WithdrawQuote input, CancellationToken ct)
    {
        var company = input.CompanyId;
        var reason = CostMath.Label(input.Reason, 240);
        await composer.CheckCompany(tenantId, company, ct, allowSuspended: true);
        return await Scope(tenantId, company, "sales.quote.withdraw", async actor =>
        {
            var release = await Releases(tenantId, company, id, input.Revision).Include(r => r.Decision)
                .SingleOrDefaultAsync(r => r.Id == input.ReleaseId, ct) ?? throw Missing();
            if (release.Decision != null) throw Conflict();
            if (release.UserId == actor.UserId) throw Forbidden();
            db.Add(new QuoteDecision(tenantId, release.Id, company, release.UserId, "withdrawn", actor.UserId,
                QuoteEvidence.Timestamp(clock), reason, null));
            await db.SaveChangesAsync(ct);
            return await Inspect(tenantId, company, id, input.Revision, actor, ct);
        }, ct, IsolationLevel.Serializable);
    }

    public async Task<AcceptanceProof> Evidence(Guid tenantId, Guid companyId, Guid id, long revision, CancellationToken ct)
    {
        await Find(tenantId, companyId, id, revision, "sales.quote.proof", ct);
        return await Scope(tenantId, companyId, "sales.quote.proof", async _ =>
        {
            var release = await Releases(tenantId, companyId, id, revision).Include(r => r.Decision)
                .SingleOrDefaultAsync(ct) ?? throw Missing();
            return QuoteEvidence.Verify(release, seal);
        }, ct);
    }
}
