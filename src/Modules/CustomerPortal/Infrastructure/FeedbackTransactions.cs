using System.Data;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;
using static CraftOS.CustomerPortal.FeedbackStaffAccess;

namespace CraftOS.CustomerPortal;

public sealed partial class CaseService
{
    // No registration, public entry point, caller-selectable mode or identity.
    internal FeedbackLinkProcess? FeedbackProcess { private get; init; }
    internal FeedbackStaffAccess? FeedbackAccess { private get; init; }

    private sealed record InvitationRow(Guid Id, long Revision, DateTime Issued, DateTime Expires);
    private sealed record ClaimRow(string Kind, Guid Request, DateTime At);
    private sealed record ReceiptRow(Guid Request, byte[] Fingerprint, DateTime At, string Outcome, int? Score);

    private Task WithFeedbackStaff(Release release, bool issue, Func<FeedbackStaff, Task> action, CancellationToken ct)
    {
        if (FeedbackAccess is null || FeedbackProcess is null || principal.SessionUser == Guid.Empty)
            throw Forbidden();
        if (release.TenantId == Guid.Empty || release.GrantId == Guid.Empty || release.CompanyId == Guid.Empty ||
            release.CustomerId == Guid.Empty || release.OrderId == Guid.Empty) throw Invalid();

        return WithTransaction(db, IsolationLevel.ReadCommitted, release.TenantId, release.GrantId,
            async tx =>
            {
                var committed = false;
                await FeedbackAccess.WithCurrentEmployee(release, async (staff, recheck) =>
                {
                    if (!staff.Authorized(release, principal.SessionUser) || !await principal.IsEnabled(staff.UserId, ct))
                        throw Forbidden();
                    // Order.Read uses the CRM link itself. Do not nest a second
                    // transaction on the same CRM context during this read.
                    var order = await orders.Read(release.TenantId, release.CustomerId, release.OrderId, ct);
                    if (order.Id != release.OrderId || order.CompanyId != release.CompanyId ||
                        order.CustomerId != release.CustomerId) throw Missing();
                    await customers.WithCustomer(release.TenantId, release.CustomerId, issue, async current =>
                    {
                        if (!staff.Matches(current)) throw Forbidden();
                        // Existing authorized results scope only; no new access to
                        // case_grant or canonical rating in either feedback mode.
                        await SetPortalScope(db, release.TenantId, staff.UserId, "results", [release.CompanyId], ct);
                        if (!await db.Set<CaseGrant>().AsNoTracking().AnyAsync(g =>
                            g.TenantId == release.TenantId && g.Id == release.GrantId &&
                            g.CompanyId == release.CompanyId && g.CustomerId == release.CustomerId &&
                            g.OrderId == release.OrderId && g.RevokedAt == null, ct)) throw Missing();
                        if (issue && await db.Set<CaseRating>().AsNoTracking().AnyAsync(r =>
                            r.TenantId == release.TenantId && r.GrantId == release.GrantId, ct)) throw Conflict();

                        await SetFeedbackScope(release, staff, null, ct);
                        await action(staff);
                        await recheck(ct);
                        ct.ThrowIfCancellationRequested();
                        await tx.CommitAsync(ct);
                        committed = true;
                        return true;
                    }, ct);
                }, ct);
                if (!committed) throw Forbidden();
                return true;
            }, ct);
    }

    private Task SetFeedbackScope(Release scope, FeedbackStaff? staff, Guid? invitation, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.tenant_id', {scope.TenantId.ToString()}, true),
                   set_config('craftos.actor_id', {staff?.UserId.ToString() ?? ""}, true),
                   set_config('craftos.companies', {staff?.CompanyId.ToString() ?? ""}, true),
                   set_config('craftos.portal', {(staff is null ? "feedback-redeem-v1" : "feedback-staff-v1")}, true),
                   set_config('craftos.feedback_membership_id', {staff?.MembershipId.ToString() ?? ""}, true),
                   set_config('craftos.feedback_employee_id', {staff?.EmployeeId.ToString() ?? ""}, true),
                   set_config('craftos.feedback_grant_id', {scope.GrantId.ToString()}, true),
                   set_config('craftos.feedback_company_id', {scope.CompanyId.ToString()}, true),
                   set_config('craftos.feedback_customer_id', {scope.CustomerId.ToString()}, true),
                   set_config('craftos.feedback_order_id', {scope.OrderId.ToString()}, true),
                   set_config('craftos.feedback_invitation_id', {invitation?.ToString() ?? ""}, true)
            """, ct);

    private Task SelectInvitation(Guid invitation, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.feedback_invitation_id', {invitation.ToString()}, true)
            """, ct);

    // Every private SELECT depends on the exact RLS scope. Only staff can
    // observe the head of the chain before narrowing to one invitation.
    private Task<bool?> Gate(CancellationToken ct) =>
        db.Database.SqlQuery<bool?>($"""SELECT active AS "Value" FROM portal.feedback_release_gate""")
            .SingleOrDefaultAsync(ct);

    private Task<InvitationRow?> LatestInvitation(CancellationToken ct) =>
        db.Database.SqlQuery<InvitationRow>($"""
            SELECT invitation_id AS "Id", revision AS "Revision", issued_at AS "Issued", expires_at AS "Expires"
            FROM portal.feedback_invitation ORDER BY revision DESC LIMIT 1
            """).SingleOrDefaultAsync(ct);

    private Task<ClaimRow?> Claim(CancellationToken ct) =>
        db.Database.SqlQuery<ClaimRow>($"""
            SELECT kind AS "Kind", request_id AS "Request", terminal_at AS "At" FROM portal.feedback_terminal_claim
            """).SingleOrDefaultAsync(ct);

    private Task<bool> IsRevoked(CancellationToken ct) =>
        db.Database.SqlQuery<bool>($"""
            SELECT EXISTS(SELECT revoked_at FROM portal.feedback_revocation) AS "Value"
            """).SingleAsync(ct);

    private Task<ReceiptRow?> Receipt(CancellationToken ct) =>
        db.Database.SqlQuery<ReceiptRow>($"""
            SELECT request_id AS "Request", fingerprint AS "Fingerprint", recorded_at AS "At",
                   outcome AS "Outcome", score AS "Score" FROM portal.feedback_receipt
            """).SingleOrDefaultAsync(ct);

    // Obtain exact PostgreSQL UTC microseconds after the lock wait. The
    // process clock and monotonic deadline are checked independently.
    private Task<DateTime> FeedbackTime(CancellationToken ct) =>
        db.Database.SqlQuery<DateTime>($"""SELECT clock_timestamp() AS "Value" """).SingleAsync(ct);

    private Task AppendClaim(Release release, InvitationRow invitation, string kind, Guid request,
        DateTime at, Guid? successor, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""
            INSERT INTO portal.feedback_terminal_claim
                (tenant_id, grant_id, invitation_id, revision, issued_at, expires_at,
                 kind, request_id, terminal_at, successor_invitation_id)
            VALUES ({release.TenantId}, {release.GrantId}, {invitation.Id}, {invitation.Revision},
                    {invitation.Issued}, {invitation.Expires}, {kind}, {request}, {at}, {successor}::uuid)
            """, ct);
}
