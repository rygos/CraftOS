using System.Collections.Immutable;
using System.Data;
using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace CraftOS.CustomerPortal;

public sealed partial class CaseService(CustomerPortalDbContext db, IPortalPrincipal principal,
    ICustomerLink customers, IOrderRegister orders, IOrderDocuments documents, IConfirmationPrinter printer) : ICustomerCases
{
    public Task<CaseLink> Share(Guid tenantId, Guid customerId, Guid orderId, ShareCase input, CancellationToken ct) =>
        Manage(tenantId, customerId, orderId, true, async (scope, order, grants) =>
        {
            if (string.IsNullOrWhiteSpace(input.Label) || input.Label.Length > 120 || input.Label.Any(char.IsControl) ||
                input.UserId == Guid.Empty || input.UserId == scope.ActorId)
                throw Invalid();
            if (!await principal.IsEnabled(input.UserId, ct)) throw Missing();
            var active = await grants.ToArrayAsync(ct);
            if (active.Length >= 25 || active.Any(g => g.UserId == input.UserId)) throw Conflict();
            var grant = new CaseGrant(tenantId, Guid.CreateVersion7(), customerId, order.CompanyId, orderId,
                input.UserId, input.Label.Trim(), scope.ActorId, DateTime.UtcNow, null, null);
            db.Add(grant);
            await db.SaveChangesAsync(ct);
            await db.Entry(grant).ReloadAsync(ct);
            return View(grant);
        }, ct);

    public Task<CaseLink[]> Releases(Guid tenantId, Guid customerId, Guid orderId, CancellationToken ct) =>
        Manage(tenantId, customerId, orderId, false, async (_, _, grants) =>
            await grants.OrderBy(g => g.Id).Select(g => new CaseLink(g.Id, g.UserId, g.Label, g.OccurredAt,
                db.Set<DeliveredConfirmation>().Where(m => m.TenantId == tenantId && m.GrantId == g.Id)
                    .Select(m => (DateTime?)m.SentAt).FirstOrDefault())).ToArrayAsync(ct), ct);

    public Task Revoke(Guid tenantId, Guid customerId, Guid orderId, Guid grantId, CancellationToken ct) =>
        Manage(tenantId, customerId, orderId, false, async (scope, _, grants) =>
        {
            var grant = await grants.SingleOrDefaultAsync(g => g.Id == grantId, ct) ?? throw Missing();
            // A failed or uncertain withdrawal must not re-open local links.
            FeedbackProcess?.RetireRelease(new(tenantId, grantId, grant.CompanyId, customerId, orderId));
            db.Entry(grant).CurrentValues.SetValues(grant with { RevokedBy = scope.ActorId, RevokedAt = DateTime.UtcNow });
            await db.SaveChangesAsync(ct);
            return true;
        }, ct, grantId);

    public Task<MyCases> List(Guid tenantId, Guid? after, CancellationToken ct) =>
        Session<MyCases>(tenantId, async (user, grants) =>
        {
            if (after is Guid cursor) grants = grants.Where(g => g.Id.CompareTo(cursor) > 0);
            var rows = await grants.OrderBy(g => g.Id).Take(26)
                .Select(g => new MyCase(g.Id, g.Label, g.OccurredAt,
                    db.Set<CaseRating>().Any(r => r.TenantId == tenantId && r.GrantId == g.Id),
                    db.Set<DeliveredConfirmation>().Any(m => m.TenantId == tenantId && m.GrantId == g.Id))).ToArrayAsync(ct);
            return new(rows.Take(25).ToArray(), rows.Length > 25 ? rows[24].Id : null);
        }, ct);

    public Task Rate(Guid tenantId, Guid grantId, RateCase input, CancellationToken ct) =>
        Session(tenantId, async (user, _) =>
        {
            if (input.Score is < 1 or > 5 || input.Comment is { Length: > 800 } || input.Comment?.Any(char.IsControl) == true)
                throw Invalid();
            // The grant cannot be revoked between checking ownership and committing the review.
            var grant = await db.Set<CaseGrant>().FromSql($"""
                SELECT * FROM portal.case_grant WHERE tenant_id = {tenantId} AND id = {grantId}
                    AND user_id = {user} AND revoked_at IS NULL FOR SHARE
                """).AsNoTracking().ToArrayAsync(ct);
            if (grant.Length != 1) throw Missing();
            db.Add(new CaseRating(tenantId, grantId, input.Score,
                string.IsNullOrWhiteSpace(input.Comment) ? null : input.Comment.Trim(), DateTime.UtcNow));
            await db.SaveChangesAsync(ct);
            return true;
        }, ct, grantId);

    public Task<CaseResults> Results(Guid tenantId, Guid customerId, Guid? after, CancellationToken ct) =>
        customers.WithCustomer(tenantId, customerId, false, scope =>
        {
            if (!scope.Rights.Activity.ReadFeedback || !scope.Rights.Activity.ReadOrders) throw Forbidden();
            var companies = scope.Companies.Select(c => c.Id).ToArray();
            return Transaction<CaseResults>(tenantId, scope.ActorId, "results", companies, async () =>
            {
                var query = from grant in db.Set<CaseGrant>().AsNoTracking()
                            join rating in db.Set<CaseRating>().AsNoTracking()
                                on new { grant.TenantId, GrantId = grant.Id } equals new { rating.TenantId, rating.GrantId }
                            where grant.TenantId == tenantId && grant.CustomerId == customerId && companies.Contains(grant.CompanyId)
                            select new { grant.Id, grant.OrderId, grant.CompanyId, rating.Score, rating.Comment, rating.SubmittedAt };
                var count = await query.LongCountAsync(ct);
                var stars = await query.SumAsync(r => (long)r.Score, ct);
                if (after is Guid cursor) query = query.Where(r => r.Id.CompareTo(cursor) > 0);
                var rows = await query.OrderBy(r => r.Id).Take(26).ToArrayAsync(ct);
                return new(rows.Take(25).Select(r =>
                    new CaseResponse(r.OrderId, r.CompanyId, r.Score, r.Comment, r.SubmittedAt)).ToArray(),
                    count, stars, rows.Length > 25 ? rows[24].Id : null);
            }, ct);
        }, ct);

    private sealed record NativeReviewOriginObservation(Guid GrantId, string Origin);

    // Internal source projection only. The existing customer link establishes
    // ReadCustomers and the exact customer, then the existing Results rights
    // are rechecked with one explicit currently visible company. No new route,
    // service registration, company inference or cross-module read is provided.
    internal Task<NativeReviewPage> ReadNativeReviewPage(Guid tenantId, Guid customerId, Guid companyId,
        NativeReviewCursor? after, CancellationToken ct)
    {
        if (tenantId == Guid.Empty || customerId == Guid.Empty || companyId == Guid.Empty) throw Invalid();
        return customers.WithCustomer(tenantId, customerId, false, scope =>
        {
            if (scope.TenantId != tenantId || scope.ActorId == Guid.Empty || scope.MembershipId == Guid.Empty ||
                !scope.Rights.Activity.ReadFeedback || !scope.Rights.Activity.ReadOrders ||
                scope.Companies.Count(c => c.Id == companyId) != 1) throw Forbidden();
            // The cursor is not a grant. Establish all current rights first,
            // then use only an exact same-scope and same-actor/member position.
            var position = after?.Position(tenantId, customerId, companyId, scope.ActorId, scope.MembershipId);
            return Transaction(tenantId, scope.ActorId, "results", [companyId], async () =>
            {
                var query = from grant in db.Set<CaseGrant>().AsNoTracking()
                            join rating in db.Set<CaseRating>().AsNoTracking()
                                on new { grant.TenantId, GrantId = grant.Id } equals new { rating.TenantId, rating.GrantId }
                            where grant.TenantId == tenantId && grant.CustomerId == customerId && grant.CompanyId == companyId
                            select new { grant.Id, grant.OrderId, rating.Score, rating.SubmittedAt };
                // The original order association belongs to the immutable
                // grant checked by Share. Historical ratings remain readable
                // after revocation, exactly as with the existing Results.
                var count = await query.LongCountAsync(ct);
                if (position is Guid cursor) query = query.Where(r => r.Id.CompareTo(cursor) > 0);
                var rows = await query.OrderBy(r => r.Id).Take(26).ToArrayAsync(ct);
                if (rows.Any(r => r.Id == Guid.Empty || r.OrderId == Guid.Empty || r.Score is < 1 or > 5 ||
                    r.SubmittedAt.Kind != DateTimeKind.Utc ||
                    r.SubmittedAt == DateTime.MinValue || r.SubmittedAt == DateTime.MaxValue))
                    throw Conflict();
                // The origin is a SQL-only immutable column, not in the existing EF
                // rating model. Read exactly this page's canonical grant identities
                // inside the same results/RLS RepeatableRead transaction. No private
                // invitation, receipt, recipient or free text is read.
                var ids = rows.Select(r => r.Id).ToArray();
                NativeReviewOriginObservation[] observed = ids.Length == 0 ? [] :
                    await db.Database.SqlQuery<NativeReviewOriginObservation>($"""
                        SELECT rating.grant_id AS "GrantId", rating.feedback_origin AS "Origin"
                        FROM portal.case_rating rating
                        JOIN portal.case_grant grant_row
                          ON grant_row.tenant_id = rating.tenant_id AND grant_row.id = rating.grant_id
                        WHERE rating.tenant_id = {tenantId} AND grant_row.customer_id = {customerId}
                          AND grant_row.company_id = {companyId} AND rating.grant_id = ANY({ids})
                        """).ToArrayAsync(ct);
                if (observed.Length != ids.Length || observed.Select(o => o.GrantId).Distinct().Count() != ids.Length ||
                    observed.Any(o => !ids.Contains(o.GrantId)))
                    throw Conflict();
                var origins = observed.ToDictionary(o => o.GrantId, o => NativeReviewOriginRules.FromInertStorage(o.Origin));
                return new NativeReviewPage(count,
                    rows.Take(25).Select(r => new NativeReviewRow(
                        new NativeReviewKey(tenantId, customerId, companyId, r.Id),
                        r.OrderId, r.Score, r.SubmittedAt, origins[r.Id])).ToImmutableArray(),
                    rows.Length > 25
                        ? new NativeReviewCursor(tenantId, customerId, companyId, scope.ActorId, scope.MembershipId, rows[24].Id)
                        : null);
            }, ct);
        }, ct);
    }

    private Task<T> Manage<T>(Guid tenantId, Guid customerId, Guid orderId, bool share,
        Func<CustomerScope, OrderEntry, IQueryable<CaseGrant>, Task<T>> action, CancellationToken ct,
        Guid? lockGrant = null)
    {
        // Withdrawal takes the release lock before any order, customer or
        // grant read. Commit still occurs inside the customer authorization.
        return lockGrant is Guid grant
            ? WithTransaction(db, IsolationLevel.Serializable, tenantId, grant, Authorized, ct)
            : Authorized(null);

        async Task<T> Authorized(IDbContextTransaction? locked)
        {
            var order = await orders.Read(tenantId, customerId, orderId, ct);
            return await customers.WithCustomer(tenantId, customerId, share, scope =>
            {
                if (!scope.Rights.Activity.ShareCase || !scope.Rights.Activity.ReadOrders ||
                    !scope.Companies.Any(c => c.Id == order.CompanyId)) throw Forbidden();
                Task<T> Apply() => action(scope, order, db.Set<CaseGrant>().Where(g =>
                    g.TenantId == tenantId && g.CustomerId == customerId && g.CompanyId == order.CompanyId &&
                    g.OrderId == orderId && g.RevokedAt == null));
                return locked is null
                    ? Transaction(tenantId, scope.ActorId, "manage", [order.CompanyId], Apply, ct)
                    : Scoped(db, locked, tenantId, scope.ActorId, "manage", [order.CompanyId], Apply, ct);
            }, ct);
        }
    }

    private Task<T> Session<T>(Guid tenantId, Func<Guid, IQueryable<CaseGrant>, Task<T>> action,
        CancellationToken ct, Guid? lockGrant = null)
    {
        var user = principal.SessionUser;
        if (user == Guid.Empty || tenantId == Guid.Empty) throw Forbidden();
        return InTransaction(db, tenantId, user, "own", [], () => action(user, db.Set<CaseGrant>().AsNoTracking()
            .Where(g => g.TenantId == tenantId && g.UserId == user && g.RevokedAt == null)), ct, lockGrant);
    }

    private Task<T> Transaction<T>(Guid tenantId, Guid actorId, string mode, Guid[] companies,
        Func<Task<T>> action, CancellationToken ct) =>
        InTransaction(db, tenantId, actorId, mode, companies, action, ct);

    internal static Task<T> InTransaction<T>(CustomerPortalDbContext db, Guid tenantId, Guid actorId,
        string mode, Guid[] companies, Func<Task<T>> action, CancellationToken ct, Guid? lockGrant = null) =>
        WithTransaction(db, mode == "manage" ? IsolationLevel.Serializable : IsolationLevel.RepeatableRead,
            tenantId, lockGrant, tx => Scoped(db, tx, tenantId, actorId, mode, companies, action, ct), ct);

    private static async Task<T> Scoped<T>(CustomerPortalDbContext db, IDbContextTransaction tx, Guid tenantId,
        Guid actorId, string mode, Guid[] companies, Func<Task<T>> action, CancellationToken ct)
    {
        await SetPortalScope(db, tenantId, actorId, mode, companies, ct);
        var result = await action();
        await tx.CommitAsync(ct);
        return result;
    }

    private static Task SetPortalScope(CustomerPortalDbContext db, Guid tenantId, Guid actorId,
        string mode, Guid[] companies, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.tenant_id', {tenantId.ToString()}, true),
                   set_config('craftos.actor_id', {actorId.ToString()}, true),
                   set_config('craftos.portal', {mode}, true),
                   set_config('craftos.companies', {string.Join(",", companies)}, true)
            """, ct);

    private static async Task<T> WithTransaction<T>(CustomerPortalDbContext db, IsolationLevel isolation,
        Guid tenantId, Guid? lockGrant, Func<IDbContextTransaction, Task<T>> action, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(isolation, ct);
        try
        {
            if (lockGrant is Guid grant) await FeedbackReleaseLock.Acquire(db, tenantId, grant, ct);
            return await action(tx);
        }
        catch (Exception e) when (e is DbUpdateConcurrencyException ||
            e.GetBaseException() is PostgresException { SqlState: "23505" or "40001" or "40P01" })
        {
            throw Conflict();
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private static CaseLink View(CaseGrant row) => new(row.Id, row.UserId, row.Label, row.OccurredAt);
    private static CustomerException Invalid() => new(CustomerError.Invalid);
    private static CustomerException Missing() => new(CustomerError.NotFound);
    private static CustomerException Conflict() => new(CustomerError.Conflict);
    private static CustomerException Forbidden() => new(CustomerError.Forbidden);
}
