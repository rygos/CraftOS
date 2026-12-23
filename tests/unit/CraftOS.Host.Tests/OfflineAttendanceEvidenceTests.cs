using System.Security.Cryptography;
using CraftOS.Identity;
using CraftOS.Identity.Contracts.V1;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class OfflineAttendanceEvidenceTests
{
    private static readonly DateTimeOffset Issued = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Session = Guid.Parse("c5a87373-f391-4d57-b6dd-ee45b837e2db");
    private static readonly AttendanceDeviceScope Profile = new(Guid.Parse("d97dd6a7-36d2-48f5-9551-86a571a33d39"),
        Guid.Parse("08df4301-c51d-4820-973b-fa966ef01a06"), Guid.Parse("47b2dce4-f534-4f4a-9b60-5f5ba66b7b56"),
        Guid.Parse("7b20d569-9598-4127-a235-503967d913da"), Guid.Parse("0c195f78-fc74-4d6e-a96d-df476d3b7907"));

    private static OwnAttendanceOperation Operation() => new(Profile, Guid.Parse("38a7041e-1b9c-4381-a8a0-c0a978285961"),
        1, 0, Issued.AddHours(1), Issued, Issued.AddMinutes(50),
        [new(TimeKind.Work, Issued, Issued.AddMinutes(45)), new(TimeKind.Break, Issued.AddMinutes(45), Issued.AddMinutes(50))]);

    private static OfflineAttendanceDelivery Delivery(ECDsa key)
    {
        var operation = Operation();
        return new(Profile.TenantId, Profile.CompanyId, Profile.UserId, Profile.MembershipId, Profile.DeviceId,
            1, 2, operation.Start, operation.End, operation.CapturedAt, operation.Digest(), key.ExportSubjectPublicKeyInfo(),
            key.SignData(operation.DeliveryProofBytes(Session, 2), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
    }

    [Fact]
    public void CaptureWindowUsesExactTicksAndExclusiveExpiryAndSupersession()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var delivery = Delivery(key);
        var issued = Issued.UtcDateTime;
        var expiry = Issued.AddHours(72).UtcDateTime;
        Assert.True(OfflineAttendanceAccess.CaptureEligible(delivery with { CapturedAt = Issued.AddHours(72).AddTicks(-1) }, issued, expiry, null));
        Assert.False(OfflineAttendanceAccess.CaptureEligible(delivery with { CapturedAt = Issued.AddHours(72) }, issued, expiry, null));
        Assert.False(OfflineAttendanceAccess.CaptureEligible(delivery with { Start = Issued.AddTicks(-1) }, issued, expiry, null));
        Assert.False(OfflineAttendanceAccess.CaptureEligible(delivery, issued, null, null));
        Assert.True(OfflineAttendanceAccess.CaptureEligible(delivery, issued, expiry, delivery.CapturedAt.UtcDateTime.AddTicks(1)));
        Assert.False(OfflineAttendanceAccess.CaptureEligible(delivery, issued, expiry, delivery.CapturedAt.UtcDateTime));
    }

    [Fact]
    public void IdentityVerifierConsumesExactTypedDeliveryBytesAndCurrentSession()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var delivery = Delivery(key);
        var expected = Convert.ToHexString(SHA256.HashData(delivery.PublicKey));
        Assert.True(OfflineAttendanceAccess.Verify(delivery, Session, expected));
        Assert.False(OfflineAttendanceAccess.Verify(delivery, Guid.NewGuid(), expected));
        Assert.False(OfflineAttendanceAccess.Verify(delivery with { CurrentRevision = 3 }, Session, expected));
        Assert.False(OfflineAttendanceAccess.Verify(delivery with { Digest = new byte[32] }, Session, expected));
        Assert.False(OfflineAttendanceAccess.Verify(delivery with { PublicKey = new byte[91] }, Session, expected));
        Assert.False(OfflineAttendanceAccess.Verify(delivery, Session, new string('0', 64)));
        Assert.False(OfflineAttendanceAccess.Verify(delivery with { Signature = new byte[8] }, Session, expected));
    }
}
