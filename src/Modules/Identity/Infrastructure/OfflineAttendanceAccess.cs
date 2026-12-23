using System.Security.Cryptography;
using System.Text;
using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

// No journal changes, no bearer issuance and no general-purpose verification
// interface. The destination transaction is nested inside the read authority
// and account lock; authorization is never returned detached from those locks.
public sealed class OfflineAttendanceAccess(IdentityDbContext db, ILoginActor actor,
    IOfflineAttendanceDirectory directory) : IOfflineAttendanceAccess
{
    public Task<T> WithDelivery<T>(OfflineAttendanceDelivery delivery,
        Func<OfflineAttendanceAuthority, Task<T>> apply, CancellationToken ct)
    {
        if (delivery.TenantId == Guid.Empty || delivery.CompanyId == Guid.Empty ||
            delivery.UserId == Guid.Empty || delivery.MembershipId == Guid.Empty ||
            delivery.DeviceId == Guid.Empty || delivery.CaptureRevision <= 0 ||
            delivery.CurrentRevision < delivery.CaptureRevision || delivery.Start >= delivery.End ||
            delivery.End > delivery.CapturedAt || delivery.Digest is not { Length: 32 } ||
            delivery.PublicKey is not { Length: 91 } || delivery.Signature is not { Length: >= 8 and <= 72 })
            throw new AccountException(AccountError.Invalid);
        // Defensive copy before awaiting any lock; the caller owns its arrays.
        delivery = delivery with { Digest = delivery.Digest.ToArray(), PublicKey = delivery.PublicKey.ToArray(),
            Signature = delivery.Signature.ToArray() };
        return directory.WithCurrent(delivery.TenantId, delivery.CompanyId, (membership, employee, workplace) =>
            db.WithSession(actor, async account =>
            {
                if (account.Id != delivery.UserId || membership != delivery.MembershipId ||
                    employee == Guid.Empty || workplace.Length != 64)
                    throw new AccountException(AccountError.Forbidden);
                var scope = new OfflineScope(delivery.TenantId, delivery.CompanyId, account.Id, membership, actor.AccessId);
                await db.Database.ExecuteSqlAsync($"""
                    SELECT pg_catalog.set_config('craftos.tenant_id', {scope.TenantId.ToString()}, true),
                           pg_catalog.set_config('craftos.membership_id', {scope.MembershipId.ToString()}, true),
                           pg_catalog.set_config('craftos.company_id', {scope.CompanyId.ToString()}, true)
                    """, ct);
                var device = db.Set<OfflineRevision>().AsNoTracking().Where(r => r.UserId == scope.UserId &&
                    r.TenantId == scope.TenantId && r.MembershipId == scope.MembershipId &&
                    r.CompanyId == scope.CompanyId && r.DeviceId == delivery.DeviceId);
                var current = await device.OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
                var capture = await device.SingleOrDefaultAsync(r => r.Revision == delivery.CaptureRevision, ct);
                var next = await device.Where(r => r.Revision > delivery.CaptureRevision)
                    .OrderBy(r => r.Revision).Select(r => (DateTime?)r.RecordedAt).FirstOrDefaultAsync(ct);
                if (current is null || capture is null || current.Revision != delivery.CurrentRevision ||
                    current.WorkplaceStamp != workplace || capture.WorkplaceStamp != workplace ||
                    current.KeyDigest != capture.KeyDigest || current.SessionId != scope.SessionId ||
                    !CaptureEligible(delivery, capture.RecordedAt, capture.ExpiresAt, next) ||
                    !Verify(delivery, scope.SessionId, current.KeyDigest))
                    throw new AccountException(AccountError.Forbidden);

                var open = true;
                async Task Recheck(CancellationToken token)
                {
                    if (!open) throw new AccountException(AccountError.Forbidden);
                    var now = DateTime.UtcNow;
                    if (current.ExpiresAt is not DateTime expiry || now < current.RecordedAt || now >= expiry ||
                        delivery.CapturedAt.UtcDateTime > now)
                        throw new AccountException(AccountError.Forbidden);
                    if (!await db.Set<AccessGrant>().AnyAsync(g => g.Id == scope.SessionId && g.UserId == scope.UserId &&
                        g.TenantId == null && g.Digest == actor.AccessDigest && g.RevokedAt == null &&
                        g.ExpiresAt > now && g.AbsoluteEnd > now, token))
                        throw new AccountException(AccountError.Unauthorized);
                    // Ordinary expiry is not a revocation. A revoked capture
                    // session never regains authority through a new grant.
                    if (!await db.Set<AccessGrant>().AnyAsync(g => g.Id == capture.SessionId &&
                        g.UserId == scope.UserId && g.TenantId == null && g.RevokedAt == null, token))
                        throw new AccountException(AccountError.Forbidden);
                }
                try
                {
                    await Recheck(ct);
                    return await apply(new(employee, scope, Recheck));
                }
                finally { open = false; }
            }, ct, holdAccountStatus: true), ct);
    }

    internal static bool CaptureEligible(OfflineAttendanceDelivery delivery, DateTime recorded,
        DateTime? expires, DateTime? superseded) => expires is DateTime end &&
        delivery.Start.UtcDateTime >= recorded && delivery.CapturedAt.UtcDateTime < end &&
        (superseded is null || delivery.CapturedAt.UtcDateTime < superseded.Value);

    internal static bool Verify(OfflineAttendanceDelivery delivery, Guid session, string expected)
    {
        var payload = FormattableString.Invariant($"CraftOS mobile own-attendance delivery v1\n{session:D}/{delivery.CurrentRevision}\n{Convert.ToHexString(delivery.Digest)}");
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), SHA256.HashData(delivery.PublicKey)))
                return false;
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(delivery.PublicKey, out var consumed);
            return consumed == delivery.PublicKey.Length &&
                key.ExportParameters(false).Curve.Oid.Value == ECCurve.NamedCurves.nistP256.Oid.Value &&
                key.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(delivery.PublicKey) &&
                key.VerifyData(Encoding.ASCII.GetBytes(payload), delivery.Signature, HashAlgorithmName.SHA256,
                    DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (CryptographicException) { return false; }
        catch (ArgumentException) { return false; }
        catch (FormatException) { return false; }
    }
}
