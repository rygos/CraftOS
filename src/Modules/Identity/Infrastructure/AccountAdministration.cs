using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

// The existing development flag also controls audit and network settings.
// Production account management must never set that flag, even temporarily.
internal static class AccountAdministration
{
    internal static Task RecordAccountProof(this IdentityDbContext db, Guid session, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT identity.record_account_proof({session})", ct);

    internal static async Task<bool> CanAdminister(this IdentityDbContext db, ILoginActor actor, CancellationToken ct)
    {
        if (actor.Kind != AccessKind.Session || actor.AccessId == Guid.Empty || actor.AccessDigest is not { Length: 64 })
            return false;
        await db.Database.ExecuteSqlAsync($"""
            SELECT pg_catalog.set_config('craftos.account_session', {actor.AccessId.ToString()}, true),
                   pg_catalog.set_config('craftos.account_digest', {actor.AccessDigest}, true)
            """, ct);
        return await db.Database.SqlQueryRaw<bool>(
            "SELECT identity.account_admin_current() AS \"Value\"").SingleAsync(ct);
    }

    internal static async Task<DateTime?> AdministrationUntil(this IdentityDbContext db, ILoginActor actor, CancellationToken ct)
    {
        if (!await db.CanAdminister(actor, ct)) return null;
        return await db.Set<AccessGrant>().Where(g => g.Id == actor.AccessId && g.UserId == actor.UserId
                && g.Digest == actor.AccessDigest && g.RevokedAt == null)
            .Select(g => (DateTime?)g.IssuedAt.AddMinutes(5)).SingleOrDefaultAsync(ct);
    }

    private static async Task Require(IdentityDbContext db, ILoginActor actor, CancellationToken ct)
    {
        if (!await db.CanAdminister(actor, ct)) throw new AccountException(AccountError.Forbidden);
    }

    internal static Task<T> ManageAccounts<T>(this IdentityDbContext db, ILoginActor actor, string operation,
        Guid? target, Func<Task<T>> execute, CancellationToken ct)
    {
        var development = actor.Kind == AccessKind.Development && actor.CanManageUsers;
        if (!development && actor.Kind != AccessKind.Session) throw new AccountException(AccountError.Forbidden);
        return db.Run(actor.UserId, development, async () =>
        {
            if (!development)
            {
                await Require(db, actor, ct);
                // Same order as withdrawal, then period handoff, then session issuance.
                await db.Database.ExecuteSqlRawAsync("SELECT pg_catalog.pg_advisory_xact_lock(147546112, 411)", ct);
            }
            if (operation == "change" && target is Guid id)
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock(hashtext('craftos.account_status'), hashtext({id.ToString("N")}))", ct);
            if (development) return await execute();

            await db.LockAccount(actor.UserId, ct);
            await Require(db, actor, ct);
            await db.Database.ExecuteSqlAsync($"""
                SELECT pg_catalog.set_config('craftos.account_operation', {operation}, true),
                       pg_catalog.set_config('craftos.account_target', {target?.ToString() ?? string.Empty}, true)
                """, ct);
            var result = await execute();
            // Expiry during a row wait or audit write rolls the entire action back.
            await Require(db, actor, ct);
            return result;
        }, ct);
    }

    internal static Task<ActivationCode> InviteAccount(this IdentityDbContext db, ILoginActor actor,
        Guid userId, CancellationToken ct) => db.ManageAccounts(actor, "invite", userId, async () =>
    {
        var target = await db.Set<UserAccount>().AsNoTracking().SingleOrDefaultAsync(a => a.Id == userId, ct)
            ?? throw new AccountException(AccountError.NotFound);
        if (!target.Enabled || target.Handle.StartsWith("dev-", StringComparison.Ordinal))
            throw new AccountException(AccountError.Conflict);
        var code = AccessKeys.Create("ac_");
        var end = AccessKeys.IssuedAt().AddMinutes(15);
        var digest = AccessKeys.Digest(code);
        if (!await db.Database.SqlQuery<bool>($"""
            SELECT identity.invite_managed_account({userId}, {digest}, {end}) AS "Value"
            """).SingleAsync(ct)) throw new AccountException(AccountError.Conflict);
        db.Record(userId, actor.UserId, null, "login.invited");
        await db.SaveChangesAsync(ct);
        return new ActivationCode(code, end);
    }, ct);

    internal static async Task RequireRemovableFactor(this IdentityDbContext db, Guid user, CancellationToken ct)
    {
        // Withdrawing the separate assignment first prevents recovery from
        // converting password-only access into administrative re-enrollment.
        if (!await db.Database.SqlQuery<bool>($"""
            SELECT identity.account_factor_removable({user}) AS "Value"
            """).SingleAsync(ct)) throw new AccountException(AccountError.Conflict);
    }
}
