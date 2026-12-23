using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

public sealed class OfflineAccess(IdentityDbContext db, ILoginActor actor, IOfflineDirectory directory,
    OfflinePolicy policy) : IOfflineAccess
{
    private const int PageSize = 25;

    public Task<OfflineDirectoryView> Read(Guid tenant, Guid company, Guid? after, CancellationToken ct) =>
        WithScope(tenant, company, async (scope, workplace, changedAt, history) =>
        {
            if (after == Guid.Empty) throw new AccountException(AccountError.Invalid);
            var latest = history.Where(r => !history.Any(other => other.DeviceId == r.DeviceId && other.Revision > r.Revision));
            if (after is Guid cursor) latest = latest.Where(r => r.DeviceId.CompareTo(cursor) > 0);
            var rows = await latest.OrderBy(r => r.DeviceId).Take(PageSize + 1).Select(r => new
            {
                Entry = r,
                ValidSession = db.Set<AccessGrant>().Any(s => s.Id == r.SessionId && s.UserId == scope.UserId
                    && s.TenantId == null && s.RevokedAt == null)
            }).ToArrayAsync(ct);
            // Ordinary end of an online session does not change a bounded offline interval.
            var now = AccessKeys.IssuedAt();
            var devices = rows.Take(PageSize).Select(r => View(r.Entry, now, r.ValidSession && r.Entry.WorkplaceStamp == workplace)).ToArray();
            return new OfflineDirectoryView(scope, policy.Hours, now, devices,
                rows.Length > PageSize ? devices[^1].DeviceId : null);
        }, ct);

    public Task<OfflineReceipt> Issue(Guid tenant, Guid company, Guid device, DeviceAuthorization authorization, CancellationToken ct) =>
        Append(tenant, company, device, authorization.RequestId, authorization.Revision, authorization, ct);

    public Task<OfflineReceipt> Revoke(Guid tenant, Guid company, Guid device, Guid requestId, long revision, CancellationToken ct) =>
        Append(tenant, company, device, requestId, revision, null, ct);

    private Task<OfflineReceipt> Append(Guid tenant, Guid company, Guid device, Guid request, long expected,
        DeviceAuthorization? proof, CancellationToken ct) => WithScope(tenant, company, async (scope, workplace, changedAt, history) =>
    {
        if (device == Guid.Empty || request == Guid.Empty || expected is < 0 or long.MaxValue)
            throw new AccountException(AccountError.Invalid);
        var key = proof is null ? null : OfflineProof.Verify(scope, device, proof);
        var last = await history.Where(r => r.DeviceId == device).OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
        if (last is not null && last.RequestId == request)
        {
            if (last.Revision != expected + 1 || last.SessionId != scope.SessionId ||
                (key is null ? last.ExpiresAt is not null : last.ExpiresAt is null || last.KeyDigest != key || last.WorkplaceStamp != workplace))
                throw new AccountException(AccountError.Conflict);
            // Recover a lost response, never a new time budget.
            var replay = AccessKeys.IssuedAt();
            return new OfflineReceipt(scope, request, replay, View(last, replay, true));
        }
        if ((last?.Revision ?? 0) != expected || last is { ExpiresAt: null } ||
            await history.AnyAsync(r => r.RequestId == request, ct))
            throw new AccountException(AccountError.Conflict);

        var now = AccessKeys.IssuedAt();
        if (key is null)
        {
            if (last is null) throw new AccountException(AccountError.NotFound);
            key = last.KeyDigest;
        }
        else
        {
            if (last is not null && key != last.KeyDigest)
                throw new AccountException(AccountError.Forbidden);
            if (last is null && await history.AnyAsync(r => r.KeyDigest == key, ct))
                throw new AccountException(AccountError.Conflict);
            var issued = await db.Set<AccessGrant>().Where(s => s.Id == scope.SessionId).Select(s => s.IssuedAt).SingleAsync(ct);
            // Renewal rotates the session credential, never its original login time.
            // Each new issuance needs a fresh login in this scope, including
            // the first registration of a replacement after loss or revocation.
            // Every new grant requires a login strictly after its current persisted
            // personnel revision; equality at database microsecond precision
            // is not evidence that the login followed the change.
            if (now < issued || now >= issued.AddMinutes(30) ||
                issued <= changedAt ||
                await history.AnyAsync(r => r.SessionId == scope.SessionId || r.RecordedAt >= issued, ct))
                throw new AccountException(AccountError.Forbidden);
        }

        var entry = new OfflineRevision(scope.UserId, scope.TenantId, scope.MembershipId, scope.CompanyId,
            device, expected + 1, request, scope.SessionId, key, workplace, now, proof is null ? null : now.AddHours(policy.Hours));
        db.Add(entry);
        db.Record(scope.UserId, scope.UserId, scope.SessionId, proof is null ? "offline.revoked" : "offline.issued");
        await db.SaveChangesAsync(ct);
        var server = AccessKeys.IssuedAt();
        return new OfflineReceipt(scope, request, server, View(entry, server, true));
    }, ct);

    private Task<T> WithScope<T>(Guid tenant, Guid company, Func<OfflineScope, string, DateTime, IQueryable<OfflineRevision>, Task<T>> action,
        CancellationToken ct)
    {
        if (tenant == Guid.Empty || company == Guid.Empty) throw new AccountException(AccountError.Invalid);
        // Shared tenant and personnel locks precede the account lock. WithSession
        // checks the current login again after waiting for any of these locks.
        return directory.WithCurrent(tenant, company, (membership, workplace, changedAt) => db.WithSession(actor, async account =>
        {
            if (membership == Guid.Empty || workplace.Length != 64) throw new AccountException(AccountError.Forbidden);
            var scope = new OfflineScope(tenant, company, account.Id, membership, actor.AccessId);
            await db.Database.ExecuteSqlAsync($"""
                SELECT pg_catalog.set_config('craftos.tenant_id', {tenant.ToString()}, true),
                       pg_catalog.set_config('craftos.membership_id', {membership.ToString()}, true),
                       pg_catalog.set_config('craftos.company_id', {company.ToString()}, true),
                       pg_catalog.set_config('craftos.offline_session', {actor.AccessId.ToString()}, true),
                       pg_catalog.set_config('craftos.offline_workplace', {workplace}, true)
                """, ct);
            var history = db.Set<OfflineRevision>().AsNoTracking().Where(r => r.UserId == scope.UserId
                && r.TenantId == tenant && r.MembershipId == membership && r.CompanyId == company);
            return await action(scope, workplace, changedAt, history);
        }, ct), ct);
    }

    private static DeviceGrant View(OfflineRevision row, DateTime now, bool validSession) =>
        new(row.DeviceId, row.Revision, row.RecordedAt, row.ExpiresAt,
            row.ExpiresAt is null ? "revoked" : now >= row.ExpiresAt ? "expired"
            : !validSession || now < row.RecordedAt ? "reauthorization-required" : "active");
}
