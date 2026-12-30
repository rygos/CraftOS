using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CraftOS.Identity;

internal static class AccountScope
{
    internal static Task<T> WithSession<T>(this IdentityDbContext db, ILoginActor actor,
        Func<UserAccount, Task<T>> action, CancellationToken ct, bool holdAccountStatus = false)
    {
        if (actor.Kind != AccessKind.Session) throw new AccountException(AccountError.Forbidden);
        return db.Run(actor.UserId, false, async () =>
        {
            // Match the status-before-row order of period handoff and account administration.
            if (holdAccountStatus)
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.account_status'), hashtext({actor.UserId.ToString("N")}))", ct);
            return await action(await db.LockSession(actor, ct));
        }, ct);
    }

    // Use inside the actor's existing Identity transaction, including a tenant-locked edit.
    internal static async Task<UserAccount> LockSession(this IdentityDbContext db, ILoginActor actor, CancellationToken ct)
    {
        if (actor.Kind != AccessKind.Session || db.Database.CurrentTransaction is null)
            throw new AccountException(AccountError.Forbidden);
        var account = await db.LockAccount(actor.UserId, ct);
        var now = DateTime.UtcNow;
        if (!await db.Set<AccessGrant>().AnyAsync(g => g.Id == actor.AccessId && g.UserId == account.Id
            && g.TenantId == null && g.Digest == actor.AccessDigest && g.RevokedAt == null && g.ExpiresAt > now
            && g.AbsoluteEnd > now, ct)) throw new AccountException(AccountError.Unauthorized);
        return account;
    }

    internal static Task<T> Run<T>(this IdentityDbContext db, Guid actorId, bool manage,
        Func<Task<T>> execute, CancellationToken ct) =>
        Transaction(db, actorId, manage, "", execute, ct);

    internal static Task<T> Lookup<T>(this IdentityDbContext db, string lookup, Func<Task<T>> execute, CancellationToken ct) =>
        Transaction(db, null, false, lookup, execute, ct);

    internal static Task SelectActor(this IdentityDbContext db, Guid id, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""
            SELECT pg_catalog.set_config('craftos.actor_id', {id.ToString()}, true),
                   pg_catalog.set_config('craftos.login_lookup', '', true)
            """, ct);

    private static async Task<T> Transaction<T>(IdentityDbContext db, Guid? actorId, bool manage, string lookup,
        Func<Task<T>> execute, CancellationToken ct)
    {
        if (actorId == Guid.Empty || actorId is null && (manage || lookup.Length == 0)) throw new AccountException(AccountError.Forbidden);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlAsync($"""
                SELECT pg_catalog.set_config('craftos.actor_id', {actorId?.ToString() ?? string.Empty}, true),
                       pg_catalog.set_config('craftos.login_lookup', {lookup}, true),
                       pg_catalog.set_config('craftos.user_admin', {(manage ? "yes" : "no")}, true),
                       pg_catalog.set_config('craftos.account_lookup_id', '', true)
                """, ct);
            var result = await execute();
            await tx.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateConcurrencyException) { throw new AccountException(AccountError.Conflict); }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { ConstraintName: "pk_factor_use" })
        {
            throw new AccountException(AccountError.Unauthorized);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { ConstraintName: "uq_account_handle" or "uq_passkey_lookup" or "pk_account_audit" or "pk_network_audit" })
        {
            throw new AccountException(AccountError.Conflict);
        }
        finally { db.ChangeTracker.Clear(); }
    }
}

public sealed class AccountRegistry(IdentityDbContext db) : IAccountRegistry
{
    public Task<IReadOnlyDictionary<Guid, string>> ActiveNames(Guid actorId, Guid[] members, CancellationToken ct) =>
        db.Run<IReadOnlyDictionary<Guid, string>>(actorId, false, async () =>
        {
            // Use the same single-account scope as IsEnabled, without granting account administration.
            var result = new Dictionary<Guid, string>();
            foreach (var id in members.Distinct())
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_catalog.set_config('craftos.account_lookup_id', {id.ToString()}, true)", ct);
                var name = await db.Set<UserAccount>().Where(u => u.Id == id && u.Enabled)
                    .Select(u => u.DisplayName).SingleOrDefaultAsync(ct);
                if (name != null) result.Add(id, name);
            }
            return result;
        }, ct);

    public Task<IReadOnlyDictionary<Guid, MemberAccountLabel>> ActiveMemberLabels(Guid actorId, Guid[] members, CancellationToken ct) =>
        db.Run<IReadOnlyDictionary<Guid, MemberAccountLabel>>(actorId, false, async () =>
        {
            // No directory query or platform administration: exact, already-authorized membership IDs only.
            var result = new Dictionary<Guid, MemberAccountLabel>();
            foreach (var id in members.Distinct())
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_catalog.set_config('craftos.account_lookup_id', {id.ToString()}, true)", ct);
                var label = await db.Set<UserAccount>().Where(u => u.Id == id && u.Enabled)
                    .Select(u => new MemberAccountLabel(u.DisplayName, u.Handle)).SingleOrDefaultAsync(ct);
                if (label != null) result.Add(id, label);
            }
            return result;
        }, ct);

    public Task<bool> IsEnabled(Guid actorId, Guid id, CancellationToken ct) =>
        db.Run(actorId, false, async () =>
        {
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_catalog.set_config('craftos.account_lookup_id', {id.ToString()}, true)", ct);
            return await db.Set<UserAccount>().AnyAsync(a => a.Id == id && a.Enabled, ct);
        }, ct);

    // Called only for IDs from the verified local manifest. Renewal must never reactivate a suspended account.
    public Task<bool> AcceptDevelopmentAccount(Guid actorId, Guid[] accountIds, CancellationToken ct) =>
        db.Run(actorId, true, async () =>
        {
            if (accountIds.Length != 2 || !accountIds.Contains(actorId) || accountIds.Contains(Guid.Empty)
                || accountIds[0] == accountIds[1]) return false;
            var known = await db.Set<UserAccount>().Where(a => accountIds.Contains(a.Id))
                .Select(a => new { a.Id, a.Enabled }).ToArrayAsync(ct);
            foreach (var id in accountIds.Order())
            {
                if (known.Any(a => a.Id == id)) continue;
                var handle = $"dev-{id:N}";
                var name = $"Testkonto {id.ToString("N")[..8]}";
                await db.Database.ExecuteSqlAsync($"""
                    WITH added AS (
                        INSERT INTO identity.account (id, handle, display_name, theme, density, enabled, revision)
                        VALUES ({id}, {handle}, {name}, 'light', 'standard', true, 1)
                        ON CONFLICT (id) DO NOTHING RETURNING id
                    )
                    INSERT INTO identity.account_audit (user_id, revision, actor_id, action, occurred_at)
                    SELECT id, 1, {actorId}, 'account.provisioned', now() FROM added
                    """, ct);
            }
            return await db.Set<UserAccount>().AnyAsync(a => a.Id == actorId && a.Enabled, ct);
        }, ct);
}
