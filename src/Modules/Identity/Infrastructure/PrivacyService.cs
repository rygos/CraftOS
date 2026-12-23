using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

public sealed class PrivacyService(IdentityDbContext db, ILoginActor actor, FactorProof proof, IPrivacyDirectory directory) : IPrivacy
{
    private const string Purpose = "privacy-erase-v1";

    public Task<Disclosure> Disclose(Guid tenantId, string? scope, string? password, string? code, CancellationToken ct) =>
        WithSubject<Disclosure>(tenantId, scope, async (member, account, selection) =>
        {
            try
            {
                await proof.Password(account, password, ct);
                await proof.RequireTotp(account.Id, code, ct);
            }
            catch (AccountException e) when (e.Error == AccountError.Unauthorized)
            {
                throw new AccountException(AccountError.Forbidden);
            }
            var (copy, stamp) = await Snapshot(member, account, selection, ct);
            var request = new FactorState(Guid.CreateVersion7(), account.Id, actor.AccessId, stamp, DateTime.UtcNow.AddMinutes(5));
            var ticket = proof.Seal(Purpose, request);
            await Record(request.Id, "disclose", copy, 0, ct);
            return new(request.Id, copy, ticket, request.ExpiresAt);
        }, ct);

    public Task<Erasure> Erase(Guid tenantId, string? scope, string? ticket, bool confirm, CancellationToken ct) =>
        WithSubject<Erasure>(tenantId, scope, async (member, account, selection) =>
        {
            if (!confirm) throw new AccountException(AccountError.Invalid);
            FactorState request;
            try { request = proof.Open(Purpose, ticket, account.Id, actor.AccessId); }
            catch (AccountException e) when (e.Error == AccountError.Unauthorized)
            {
                throw new AccountException(AccountError.Forbidden);
            }
            var (copy, stamp) = await Snapshot(member, account, selection, ct);
            if (request.Payload != stamp || request.ExpiresAt <= DateTime.UtcNow ||
                !await db.Set<PrivacyReceipt>().AnyAsync(r => r.CaseId == request.Id && r.Action == "disclose", ct) ||
                await db.Set<PrivacyReceipt>().AnyAsync(r => r.CaseId == request.Id && r.Action == "erase", ct))
                throw new AccountException(AccountError.Conflict);

            // A short-lived disclosure from before deployment, a database
            // restart or supported restore needs to be requested again. The
            // receipt trigger repeats this exact predicate during the commit.
            if (copy.Profile is not null && !await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS (
                    SELECT 1 FROM identity.privacy_receipt d
                    WHERE d.case_id = {request.Id} AND d.action = 'disclose'
                      AND d.user_id = {account.Id} AND d.tenant_id = {member.TenantId}
                      AND d.membership_id = {member.MembershipId} AND d.scope = 'tenant-and-profile'
                      AND d.occurred_at <= clock_timestamp()
                      AND d.occurred_at > clock_timestamp() - interval '5 minutes'
                      AND CASE WHEN d.receipt_transaction <> pg_current_xact_id()
                        AND (d.receipt_postmaster_started, d.receipt_database_oid, d.receipt_system_identifier) =
                            (pg_postmaster_start_time(), (SELECT oid FROM pg_database WHERE datname = current_database()),
                             (SELECT system_identifier FROM pg_control_system()))
                        THEN pg_xact_status(d.receipt_transaction) = 'committed' ELSE false END
                ) AS "Value"
                """).SingleAsync(ct))
                throw new AccountException(AccountError.Conflict);

            var ids = copy.Tokens.Where(t => t.Hold is null).Select(t => t.Id).ToArray();
            var now = DateTime.UtcNow;
            await Tokens(member).Where(g => g.RevokedAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(g => g.RevokedAt, now), ct);
            var removed = await db.Database.SqlQuery<int>($"""
                SELECT identity.purge_revoked({request.Id}, {ids}) AS "Value"
                """).SingleAsync(ct);
            if (removed != ids.Length) throw new AccountException(AccountError.Conflict);
            // The exact single-use erase receipt now performs the fixed
            // profile reset and its account audit in the same transaction.
            // No direct self-name update or detached privacy override.
            await Record(request.Id, "erase", copy, removed, ct);
            return new(request.Id, removed, copy.Tokens.Length - removed, copy.Profile is not null, copy.Retained);
        }, ct);

    private Task<T> WithSubject<T>(Guid tenantId, string? scope,
        Func<PrivacyMembership, UserAccount, string, Task<T>> action, CancellationToken ct)
    {
        if (actor.Kind != AccessKind.Session) throw new AccountException(AccountError.Forbidden);
        if (scope is not ("tenant" or "tenant-and-profile")) throw new AccountException(AccountError.Invalid);
        return directory.WithSubject(tenantId, member => db.WithSession(actor, async account =>
        {
            await PermissionScope.Select(db, member.TenantId, member.MembershipId, false, ct);
            return await action(member, account, scope);
        }, ct), ct);
    }

    private IQueryable<AccessGrant> Tokens(PrivacyMembership member) =>
        db.Set<AccessGrant>().Where(g => g.UserId == actor.UserId && g.TenantId == member.TenantId &&
            g.MembershipId == member.MembershipId);

    private async Task<(PersonalCopy Copy, string Stamp)> Snapshot(PrivacyMembership member, UserAccount account,
        string scope, CancellationToken ct)
    {
        var profile = scope == "tenant-and-profile"
            ? new PersonalProfile(account.Handle, account.DisplayName, account.Theme, account.Density, account.Revision) : null;
        var grants = await Tokens(member).AsNoTracking().OrderBy(g => g.Id).ToArrayAsync(ct);
        var holds = await db.Set<PrivacyHold>().AsNoTracking().ToDictionaryAsync(h => h.GrantId, ct);
        var items = grants.Select(g => new PersonalToken(g.Id, g.Label, g.IssuedAt, g.ExpiresAt, g.RevokedAt,
            holds.TryGetValue(g.Id, out var h) ? new Retention(h.Reason, h.ReviewOn) : null)).ToArray();
        var policy = await db.Set<MemberPolicy>().SingleOrDefaultAsync(m => m.TenantId == member.TenantId &&
            m.MembershipId == member.MembershipId && m.UserId == account.Id, ct);
        var rights = new PersonalRights([], [], [], []);
        if (policy is not null)
        {
            var roles = await db.Set<PermissionRole>().Where(r => r.TenantId == member.TenantId && policy.RoleIds.Contains(r.Id))
                .OrderBy(r => r.Id).ToArrayAsync(ct);
            rights = new(roles.Select(r => r.Name).ToArray(), policy.Allow, policy.Deny, PermissionScope.Resolve(policy, roles));
        }
        var copy = new PersonalCopy(account.Id, scope, member, rights, profile, items,
            ["active-account", "active-membership", "audit-integrity"]);
        // Bind the short-lived confirmation to the reviewed values and to rotations invisible in the copy.
        var totpEnabled = await db.Set<SecondFactor>().AnyAsync(f => f.UserId == account.Id, ct);
        var stamp = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            copy, totpEnabled, actor.AccessDigest, tokens = grants.Select(g => g.Digest)
        }));
        return (copy, Convert.ToHexString(stamp));
    }

    private async Task Record(Guid id, string action, PersonalCopy copy, int removed, CancellationToken ct)
    {
        var member = copy.Membership;
        db.Add(new PrivacyReceipt(id, action, actor.UserId, member.TenantId, member.MembershipId, copy.Scope,
            removed, copy.Tokens.Count(t => t.Hold is not null), DateTime.UtcNow));
        db.Record(actor.UserId, actor.UserId, null, action == "erase" ? "privacy.erased" : "privacy.disclosed");
        await db.SaveChangesAsync(ct);
    }
}
