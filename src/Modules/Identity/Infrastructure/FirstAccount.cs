using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

// Not a web service. The operator id is the independently authenticated
// approver named in the bootstrap decision, never the new account.
public sealed class FirstAccount
{
    private readonly UserAccount account;
    private readonly Guid installation, decision, approver;

    public FirstAccount(Guid installationId, Guid decisionId, Guid operatorId, Guid userId,
        string handle, string displayName)
    {
        Guid[] ids = [installationId, decisionId, operatorId, userId];
        if (ids.Distinct().Count() != ids.Length || ids.Any(id => id.Version != 4 || id.Variant is < 8 or > 11))
            throw new InvalidOperationException();
        (installation, decision, approver) = (installationId, decisionId, operatorId);
        account = UserService.NewAccount(userId, handle, displayName);
        if (account.Handle != handle || account.DisplayName != displayName) throw new InvalidOperationException();
    }

    public async Task<(string Code, DateTime ExpiresAt)> Claim(IdentityDbContext db, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException();
        await db.Database.ExecuteSqlAsync($"""
            LOCK TABLE identity.first_administrator, identity.account, identity.login_key IN SHARE ROW EXCLUSIVE MODE;
            SELECT pg_catalog.set_config('craftos.initial_user', {account.Id.ToString()}, true),
                   pg_catalog.set_config('craftos.initial_operator', {approver.ToString()}, true)
            """, ct);
        if (!await db.Database.SqlQuery<bool>($"""
            SELECT current_user = 'craftos_identity_owner' AND session_user = 'craftos_host_migrator'
                AND identity.first_administrator_grants_ok()
                AND NOT EXISTS (SELECT FROM identity.first_administrator)
                AND NOT EXISTS (SELECT FROM identity.account) AS "Value"
            """).SingleAsync(ct)) throw new InvalidOperationException();

        var (key, invitation) = SessionService.NewInvitation(account.Id, 0);
        var issued = invitation.ExpiresAt.AddMinutes(-15);
        db.Add(account);
        db.Add(key);
        db.Add(new UserChange(account.Id, 1, approver, "account.initialized", issued));
        db.Record(account.Id, approver, null, "login.invited");
        await db.SaveChangesAsync(ct);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO identity.first_administrator
                (installation_id, decision_id, operator_id, user_id, issued_at, expires_at,
                 activation_binding, server_id, database_oid, marker_oid, postmaster_started)
            VALUES ({installation}, {decision}, {approver}, {account.Id}, {issued}, {invitation.ExpiresAt},
                    sha256(convert_to({key.CodeDigest}, 'UTF8')), (pg_control_system()).system_identifier,
                    (SELECT oid FROM pg_database WHERE datname = current_database()),
                    'identity.first_administrator'::regclass::oid, pg_postmaster_start_time())
            """, ct);
        if (!await db.Database.SqlQuery<bool>($"""
            SELECT identity.first_administrator_grants_ok() AND identity.first_account_state({account.Id}) = 1 AS "Value"
            """).SingleAsync(ct)) throw new InvalidOperationException();
        return (invitation.Code, invitation.ExpiresAt);
    }
}

internal enum FirstAccountState { Ordinary, Enrolling, Confirmed, Isolated }

internal static class FirstEnrollment
{
    internal static async Task<FirstAccountState> FirstState(this IdentityDbContext db, Guid id, CancellationToken ct) =>
        (FirstAccountState)await db.Database.SqlQuery<int>($"""
            SELECT identity.first_account_state({id}) AS "Value"
            """).SingleAsync(ct);

    internal static async Task ConfirmFirstEnrollment(this IdentityDbContext db, Guid id, Guid session, CancellationToken ct)
    {
        var state = await db.FirstState(id, ct);
        if (state == FirstAccountState.Isolated) throw new AccountException(AccountError.Unauthorized);
        if (state != FirstAccountState.Enrolling) return;
        // The confirmation, proof of possession, retirement of the enrollment
        // session and audit commit together. This session never changes scope.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO identity.first_confirmation (user_id, session_id) VALUES ({id}, {session})
            """, ct);
        var now = AccessKeys.IssuedAt();
        if (await db.Set<AccessGrant>().Where(g => g.Id == session && g.UserId == id && g.TenantId == null
                && g.RevokedAt == null && g.ExpiresAt > now && g.AbsoluteEnd > now)
            .ExecuteUpdateAsync(set => set.SetProperty(g => g.RevokedAt, now), ct) != 1)
            throw new AccountException(AccountError.Unauthorized);
        db.Record(id, id, session, "session.revoked");
        await db.SaveChangesAsync(ct);
    }
}
