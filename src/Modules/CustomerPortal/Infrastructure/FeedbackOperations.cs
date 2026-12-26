using System.Data;
using System.Security.Cryptography;
using System.Text;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.CustomerPortal;

internal enum FeedbackDecision { Denied, Applied, Repeat }

public sealed partial class CaseService
{
    // Trusted transport supplies only a fresh digest. A successful return is
    // required before any later one-time delivery. The private key is only
    // for exact staff withdrawal/replacement. Never put it in a public DTO.
    internal async Task<Guid> IssueFeedback(Release release, Guid request, ReadOnlyMemory<byte> freshDigest,
        Guid? replace, CancellationToken ct)
    {
        if (request == Guid.Empty || replace == Guid.Empty || freshDigest.Length != DigestBytes) throw Invalid();
        var process = FeedbackProcess ?? throw Forbidden();
        var digest = freshDigest.ToArray();
        Binding? binding = null;
        Reservation? reservation = null;
        try
        {
            await WithFeedbackStaff(release, issue: true, async staff =>
            {
                var active = await Gate(ct);
                if (active == false) throw Missing();
                var prior = await LatestInvitation(ct);
                if (prior?.Id != replace) throw Conflict();
                if (prior is not null)
                {
                    await SelectInvitation(prior.Id, ct);
                    if (await Claim(ct) is not null || await IsRevoked(ct)) throw Conflict();
                }

                var issued = await FeedbackTime(ct);
                if (prior is not null && issued < prior.Issued) throw Conflict();
                var expires = issued + Lifetime;
                var id = Guid.NewGuid();
                var revision = checked((prior?.Revision ?? 0L) + 1);
                binding = new(release, id, staff.UserId, staff.MembershipId, issued, expires);
                // No persistent write (including the first gate) before the
                // exact process reservation. A live predecessor blocks it.
                reservation = process.Reserve(binding, digest) ?? throw Conflict();
                if (active is null)
                    await db.Database.ExecuteSqlAsync($"""
                        INSERT INTO portal.feedback_release_gate
                            (tenant_id, grant_id, company_id, customer_id, order_id, active)
                        VALUES ({release.TenantId}, {release.GrantId}, {release.CompanyId},
                                {release.CustomerId}, {release.OrderId}, true)
                        """, ct);
                if (prior is not null)
                    await AppendClaim(release, prior, "superseded", request, issued, id, ct);
                await SelectInvitation(id, ct);
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO portal.feedback_invitation
                        (tenant_id, grant_id, invitation_id, company_id, customer_id, order_id,
                         issued_by, issuer_membership_id, issued_at, expires_at, digest, revision,
                         issue_request_id, predecessor_invitation_id)
                    VALUES ({release.TenantId}, {release.GrantId}, {id}, {release.CompanyId},
                            {release.CustomerId}, {release.OrderId}, {staff.UserId}, {staff.MembershipId},
                            {issued}, {expires}, {digest}, {revision}, {request}, {replace}::uuid)
                    """, ct);
            }, ct);
            // Cancellation during staff cleanup after commit must retire the reservation.
            ct.ThrowIfCancellationRequested();
        }
        catch
        {
            if (reservation is not null) process.Confirm(reservation, binding!, digest, committed: false);
            throw;
        }
        if (reservation is null || binding is null || !process.Confirm(reservation, binding, digest, committed: true))
            throw Conflict();
        return binding.InvitationId;
    }

    internal Task RevokeFeedback(Release release, Guid invitation, Guid request, CancellationToken ct)
    {
        if (invitation == Guid.Empty || request == Guid.Empty) throw Invalid();
        return WithFeedbackStaff(release, issue: false, async staff =>
        {
            if (await Gate(ct) != true) throw Missing();
            var latest = await LatestInvitation(ct);
            if (latest is null || latest.Id != invitation) throw Missing();
            await SelectInvitation(invitation, ct);
            if (await IsRevoked(ct)) throw Conflict();
            var claim = await Claim(ct);
            if (claim is not null && (claim.Kind is not ("stars" or "skip") || claim.Request == request))
                throw Conflict();
            var now = await FeedbackTime(ct);
            if (now < (claim?.At ?? latest.Issued)) throw Conflict();
            FeedbackProcess!.RetireInvitation(release, invitation);
            if (claim is null)
                await AppendClaim(release, latest, "revoked", request, now, null, ct);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO portal.feedback_revocation
                    (tenant_id, grant_id, invitation_id, issued_at, expires_at, revoked_by, revoker_membership_id,
                     revoked_at, request_id, claim_kind, claim_request_id, claim_at)
                VALUES ({release.TenantId}, {release.GrantId}, {invitation}, {latest.Issued}, {latest.Expires},
                        {staff.UserId}, {staff.MembershipId}, {now}, {request}, {claim?.Kind ?? "revoked"},
                        {claim?.Request ?? request}, {claim?.At ?? now})
                """, ct);
        }, ct);
    }

    // Only the confirmed process digest resolves a scope. No tenant, actor,
    // release, authorization flag, time or response fingerprint from a request.
    internal async Task<FeedbackDecision> RedeemFeedback(ReadOnlyMemory<byte> presentedDigest, Guid request,
        Disposition outcome, int? score, CancellationToken ct)
    {
        if (FeedbackProcess is not { } process || request == Guid.Empty || presentedDigest.Length != DigestBytes ||
            (outcome, score) is not ((Disposition.Stars, >= 1 and <= 5) or (Disposition.Skip, null)))
            return FeedbackDecision.Denied;
        var digest = presentedDigest.ToArray();
        if (process.Resolve(digest) is not { ReleaseScope: { } release } binding) return FeedbackDecision.Denied;
        var kind = outcome == Disposition.Stars ? "stars" : "skip";
        var fingerprint = SHA256.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant(
            $"craftos.portal.feedback-response.v1:{binding.InvitationId:N}:{request:N}:{kind}:{score}")));
        try
        {
            return await WithTransaction(db, IsolationLevel.ReadCommitted, release.TenantId, release.GrantId,
                async tx =>
                {
                    if (process.Resolve(digest) != binding) return FeedbackDecision.Denied;
                    await SetFeedbackScope(release, null, binding.InvitationId, ct);
                    if (await Gate(ct) != true) return FeedbackDecision.Denied;
                    var row = await LatestInvitation(ct);
                    if (row is null || row.Id != binding.InvitationId || row.Issued != binding.IssuedAtUtc.UtcDateTime ||
                        row.Expires != binding.ExpiresAtUtc.UtcDateTime || await IsRevoked(ct))
                        return FeedbackDecision.Denied;
                    if (await Claim(ct) is { } claim)
                    {
                        // The validated deferred score FKs already prove the
                        // canonical row for a committed stars receipt. No SELECT
                        // on case_rating, including on an exact neutral repeat.
                        if (claim.Kind != kind || claim.Request != request || await Receipt(ct) is not { } receipt ||
                            receipt.Outcome != kind || receipt.Score != score || claim.At != receipt.At ||
                            !process.CanRepeat(binding, digest, request, fingerprint, outcome, receipt.Request,
                                receipt.Fingerprint, receipt.Outcome == "stars" ? Disposition.Stars : Disposition.Skip,
                                receipt.At)) return FeedbackDecision.Denied;
                        await tx.CommitAsync(ct);
                        return FeedbackDecision.Repeat;
                    }

                    var now = await FeedbackTime(ct);
                    if (!process.RetireForCommit(binding, digest, request, fingerprint, outcome, now))
                        return FeedbackDecision.Denied;
                    await AppendClaim(release, row, kind, request, now, null, ct);
                    await db.Database.ExecuteSqlAsync($"""
                        INSERT INTO portal.feedback_receipt
                            (tenant_id, grant_id, invitation_id, request_id, fingerprint, issued_at,
                             expires_at, recorded_at, outcome, score)
                        VALUES ({release.TenantId}, {release.GrantId}, {row.Id}, {request}, {fingerprint},
                                {row.Issued}, {row.Expires}, {now}, {kind}, {score}::integer)
                        """, ct);
                    if (score is int stars)
                        await db.Database.ExecuteSqlAsync($"""
                            INSERT INTO portal.case_rating
                                (tenant_id, grant_id, score, comment, submitted_at, feedback_origin)
                            VALUES ({release.TenantId}, {release.GrantId}, {stars}, NULL, {now}, 'feedback-link')
                            """, ct);
                    await tx.CommitAsync(ct);
                    return FeedbackDecision.Applied;
                }, ct);
        }
        catch (CustomerException e) when (e.Error == CustomerError.Conflict)
        {
            // An account rating can have won since issuance. Never retry a
            // burned first use or turn the failed transaction into a receipt.
            return FeedbackDecision.Denied;
        }
    }
}
