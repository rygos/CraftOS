using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

public sealed class SessionService(IdentityDbContext db, ILoginActor actor) : ISessions
{
    private Guid User => actor.UserId;

    public Task<ActivationCode> IssueActivation(Guid userId, CancellationToken ct)
    {
        if (!actor.CanManageUsers) throw new AccountException(AccountError.Forbidden);
        return db.Run(User, true, async () =>
        {
            var target = await db.Set<UserAccount>().FromSql(
                $"SELECT * FROM identity.account WHERE id = {userId} FOR UPDATE").SingleOrDefaultAsync(ct)
                ?? throw new AccountException(AccountError.NotFound);
            if (!target.Enabled || target.Handle.StartsWith("dev-", StringComparison.Ordinal)
                || await db.FirstState(userId, ct) != FirstAccountState.Ordinary)
                throw new AccountException(AccountError.Conflict);
            var prior = await db.Set<LoginKey>().SingleOrDefaultAsync(k => k.UserId == userId, ct);
            if (prior?.PasswordHash is not null) throw new AccountException(AccountError.Conflict);
            var (next, invitation) = NewInvitation(userId, prior?.Revision ?? 0);
            if (prior is null) db.Add(next);
            else db.Entry(prior).CurrentValues.SetValues(next);
            db.Record(userId, User, null, "login.invited");
            await db.SaveChangesAsync(ct);
            return invitation;
        }, ct);
    }

    internal static (LoginKey Key, ActivationCode Invitation) NewInvitation(Guid userId, long priorRevision)
    {
        var code = AccessKeys.Create("ac_");
        var end = AccessKeys.IssuedAt().AddMinutes(15);
        return (new LoginKey(userId, null, AccessKeys.Digest(code), end, checked(priorRevision + 1)), new ActivationCode(code, end));
    }

    private IQueryable<AccessGrant> Active()
    {
        var now = DateTime.UtcNow;
        return db.Set<AccessGrant>().Where(g => g.UserId == User && g.RevokedAt == null
            && g.ExpiresAt > now && g.AbsoluteEnd > now);
    }

    // Serialize issuance and renewal with suspension and recheck the calling session after any lock wait.
    private Task<T> WithAccess<T>(Func<Task<T>> action, CancellationToken ct) =>
        db.Run(User, false, async () =>
        {
            await db.LockAccount(User, ct);
            if (actor.Kind == AccessKind.ApiToken || (actor.Kind == AccessKind.Session &&
                !await Active().AnyAsync(g => g.Id == actor.AccessId && g.TenantId == null && g.Digest == actor.AccessDigest, ct)))
                throw new AccountException(AccountError.Unauthorized);
            return await action();
        }, ct);

    public Task<SessionView[]> List(CancellationToken ct) => WithAccess(() =>
        Active().Where(g => g.TenantId == null).OrderByDescending(g => g.IssuedAt)
            .Select(g => new SessionView(g.Id, g.Label, g.IssuedAt, g.ExpiresAt, g.AbsoluteEnd,
                g.Id == actor.AccessId)).ToArrayAsync(ct), ct);

    public Task<SignedIn> Renew(CancellationToken ct) => WithAccess(async () =>
    {
        if (actor.Kind != AccessKind.Session) throw new AccountException(AccountError.Forbidden);
        var grant = await Active().SingleOrDefaultAsync(g => g.Id == actor.AccessId && g.TenantId == null, ct)
            ?? throw new AccountException(AccountError.Unauthorized);
        var secret = AccessKeys.Create("ss_");
        var expiry = AccessKeys.IssuedAt().AddMinutes(30);
        if (expiry > grant.AbsoluteEnd) expiry = grant.AbsoluteEnd;
        db.Entry(grant).CurrentValues.SetValues(grant with { Digest = AccessKeys.Digest(secret), ExpiresAt = expiry });
        db.Record(User, User, grant.Id, "session.renewed");
        await db.SaveChangesAsync(ct);
        return new SignedIn(secret, grant.Id, expiry, grant.AbsoluteEnd);
    }, ct);

    public Task Revoke(Guid sessionId, CancellationToken ct) => WithAccess(async () =>
    {
        var grant = await Active().SingleOrDefaultAsync(g => g.Id == sessionId && g.TenantId == null, ct)
            ?? throw new AccountException(AccountError.NotFound);
        return await Disable(grant, "session.revoked", ct);
    }, ct);

    public Task<TokenView[]> ListTokens(Guid tenantId, Guid membershipId, CancellationToken ct) => WithAccess(async () =>
    {
        var grants = await Tokens(tenantId, membershipId).OrderBy(g => g.Label).ThenBy(g => g.Id).ToArrayAsync(ct);
        return grants.Select(View).ToArray();
    }, ct);

    public Task<IssuedToken> IssueToken(Guid tenantId, Guid membershipId, string? name, int hours, CancellationToken ct) =>
        WithAccess(async () =>
        {
            if (hours is < 1 or > 720) throw new AccountException(AccountError.Invalid);
            var now = AccessKeys.IssuedAt();
            var secret = AccessKeys.Create("at_");
            var grant = new AccessGrant(Guid.CreateVersion7(), User, AccessKeys.Label(name), AccessKeys.Digest(secret),
                now, now.AddHours(hours), now.AddHours(hours), null, tenantId, membershipId);
            db.Add(grant);
            db.Record(User, User, grant.Id, "token.created");
            await db.SaveChangesAsync(ct);
            return new IssuedToken(View(grant), secret);
        }, ct);

    public Task<IssuedToken> RotateToken(Guid tenantId, Guid membershipId, Guid tokenId, CancellationToken ct) =>
        WithAccess(async () =>
        {
            var grant = await FindToken(tenantId, membershipId, tokenId, ct);
            var secret = AccessKeys.Create("at_");
            db.Entry(grant).Property(g => g.Digest).CurrentValue = AccessKeys.Digest(secret);
            db.Record(User, User, grant.Id, "token.rotated");
            await db.SaveChangesAsync(ct);
            return new IssuedToken(View(grant), secret);
        }, ct);

    public Task RevokeToken(Guid tenantId, Guid membershipId, Guid tokenId, CancellationToken ct) =>
        WithAccess(async () => await Disable(await FindToken(tenantId, membershipId, tokenId, ct), "token.revoked", ct), ct);

    private IQueryable<AccessGrant> Tokens(Guid tenantId, Guid membershipId) =>
        Active().Where(g => g.TenantId == tenantId && g.MembershipId == membershipId);

    private async Task<AccessGrant> FindToken(Guid tenantId, Guid membershipId, Guid tokenId, CancellationToken ct) =>
        await Tokens(tenantId, membershipId).SingleOrDefaultAsync(g => g.Id == tokenId, ct)
        ?? throw new AccountException(AccountError.NotFound);

    private async Task<bool> Disable(AccessGrant grant, string action, CancellationToken ct)
    {
        db.Entry(grant).Property(g => g.RevokedAt).CurrentValue = DateTime.UtcNow;
        db.Record(User, User, grant.Id, action);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static TokenView View(AccessGrant grant) =>
        new(grant.Id, grant.Label, grant.TenantId!.Value, "tenant:read", grant.ExpiresAt);
}
