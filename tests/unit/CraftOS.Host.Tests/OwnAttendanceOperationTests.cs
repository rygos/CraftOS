using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class OwnAttendanceOperationTests
{
    private static Guid Id(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");
    private static readonly AttendanceDeviceScope Scope = new(Id(1), Id(2), Id(3), Id(4), Id(5));
    private static readonly DateTimeOffset Start = new(2026, 10, 25, 0, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(1).AddTicks(1);
    private static readonly DateTimeOffset Captured = End.AddMinutes(1);
    private static readonly TimeInterval[] Segments = [
        new(TimeKind.Work, Start, Start.AddMinutes(30)),
        new(TimeKind.Travel, Start.AddMinutes(30), End)
    ];

    private static OwnAttendanceOperation Create(AttendanceDeviceScope? scope = null, Guid? id = null,
        long captureRevision = 1, long expectedVersion = 0, DateTimeOffset? captured = null,
        DateTimeOffset? start = null, DateTimeOffset? end = null, IEnumerable<TimeInterval>? intervals = null) =>
        new(scope ?? Scope, id ?? Id(6), captureRevision, expectedVersion, captured ?? Captured,
            start ?? Start, end ?? End, intervals ?? Segments);

    [Fact]
    public void CanonicalVectorIsInvariantAndPreservesHundredNanoseconds()
    {
        var intent = Create();
        var canonical = string.Join('\n', "CraftOS mobile own-attendance operation v1",
            "00000000-0000-0000-0000-000000000001/00000000-0000-0000-0000-000000000002/00000000-0000-0000-0000-000000000003/00000000-0000-0000-0000-000000000004/00000000-0000-0000-0000-000000000005",
            "00000000-0000-0000-0000-000000000006/1/0",
            "CAPTURE/START/END/2", "Work/START/MIDDLE", "Travel/MIDDLE/END")
            .Replace("CAPTURE", Captured.UtcTicks.ToString(CultureInfo.InvariantCulture))
            .Replace("START", Start.UtcTicks.ToString(CultureInfo.InvariantCulture))
            .Replace("END", End.UtcTicks.ToString(CultureInfo.InvariantCulture))
            .Replace("MIDDLE", Start.AddMinutes(30).UtcTicks.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(Encoding.ASCII.GetBytes(canonical), intent.CanonicalBytes());
        Assert.Equal("28FE90FD885D6EB2ADFEA950849ED17F678DE59C1C1B2D755C1841BE9B6D219A", Convert.ToHexString(intent.Digest()));
        Assert.Equal(Encoding.ASCII.GetBytes("CraftOS mobile own-attendance delivery v1\n00000000-0000-0000-0000-000000000007/2\n28FE90FD885D6EB2ADFEA950849ED17F678DE59C1C1B2D755C1841BE9B6D219A"),
            intent.DeliveryProofBytes(Id(7), 2));
        // The two local Berlin autumn 02:30 occurrences are different instants,
        // but equivalent offsets on the same UTC instants are one semantic payload.
        var equivalent = Create(captured: Captured.ToOffset(TimeSpan.FromHours(1)),
            start: Start.ToOffset(TimeSpan.FromHours(2)), end: End.ToOffset(TimeSpan.FromHours(1)),
            intervals: Segments.Select(i => new TimeInterval(i.Kind,
                i.Start.ToOffset(TimeSpan.FromHours(2)), i.End.ToOffset(TimeSpan.FromHours(1)))));
        Assert.Equal(intent.Digest(), equivalent.Digest());
        Assert.NotEqual(Convert.ToHexString(intent.Digest()), Convert.ToHexString(Create(captured: Captured.AddTicks(1)).Digest()));
    }

    [Fact]
    public void OperationIsImmutableAndDeliveryProofChangesAfterFreshLogin()
    {
        var entries = Segments.ToArray();
        var intent = Create(intervals: entries);
        var digest = intent.Digest();
        entries[0] = entries[0] with { Kind = TimeKind.Break };
        Assert.Equal(digest, intent.Digest());
        Assert.NotEqual(intent.DeliveryProofBytes(Id(7), 1), intent.DeliveryProofBytes(Id(8), 2));
        Assert.Equal(digest, intent.Digest());
    }

    [Fact]
    public void ValidProofBindsEveryScopeAndVersionAndOperationField()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var publicKey = key.ExportSubjectPublicKeyInfo();
        var keyDigest = SHA256.HashData(publicKey);
        var intent = Create();
        byte[] Sign(byte[] message) => key.SignData(message, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        var proof = Sign(intent.DeliveryProofBytes(Id(7), 2));
        Assert.True(intent.VerifyDelivery(Id(7), 2, keyDigest, publicKey, proof));
        Assert.False(intent.VerifyDelivery(Id(8), 2, keyDigest, publicKey, proof));
        Assert.False(intent.VerifyDelivery(Id(7), 3, keyDigest, publicKey, proof));
        Assert.False(intent.VerifyDelivery(Id(7), 0, keyDigest, publicKey, proof));
        Assert.True(intent.VerifyDelivery(Id(8), 3, keyDigest, publicKey, Sign(intent.DeliveryProofBytes(Id(8), 3))));
        foreach (var altered in new[] {
            Create(scope: Scope with { TenantId = Id(9) }), Create(scope: Scope with { CompanyId = Id(9) }),
            Create(scope: Scope with { UserId = Id(9) }), Create(scope: Scope with { MembershipId = Id(9) }),
            Create(scope: Scope with { DeviceId = Id(9) }), Create(id: Id(9)), Create(captureRevision: 2),
            Create(captured: Captured.AddTicks(1)), Create(start: Start.AddTicks(-1)),
            Create(end: End.AddTicks(1)), Create(intervals: [Segments[0] with { Kind = TimeKind.Break }, Segments[1]]),
            Create(intervals: [Segments[0] with { End = Segments[0].End.AddTicks(-1) }, Segments[1]])
        })
            Assert.False(altered.VerifyDelivery(Id(7), 2, keyDigest, publicKey, proof));

        // A signature made for #319 device issuance has a distinct domain.
        var issuance = Encoding.UTF8.GetBytes($"CraftOS offline v1\n{Scope.TenantId:D}/{Scope.CompanyId:D}/{Scope.UserId:D}/{Scope.MembershipId:D}/{Scope.DeviceId:D}\n{Id(7):D}/{Id(6):D}/1");
        Assert.False(intent.VerifyDelivery(Id(7), 2, keyDigest, publicKey, Sign(issuance)));
    }

    [Fact]
    public void RejectsMalformedOrUntrustedProofAndInvalidTypedIntents()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var different = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var publicKey = key.ExportSubjectPublicKeyInfo();
        var keyDigest = SHA256.HashData(publicKey);
        var intent = Create();
        var message = intent.DeliveryProofBytes(Id(7), 1);
        var proof = key.SignData(message, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        Assert.False(intent.VerifyDelivery(Id(7), 1, SHA256.HashData(different.ExportSubjectPublicKeyInfo()), publicKey, proof));
        Assert.False(intent.VerifyDelivery(Id(7), 1, keyDigest, different.ExportSubjectPublicKeyInfo(), proof));
        Assert.False(intent.VerifyDelivery(Id(7), 1, keyDigest, [.. publicKey, 0], proof));
        Assert.False(intent.VerifyDelivery(Id(7), 1, keyDigest, publicKey, [.. proof, 0]));
        Assert.False(intent.VerifyDelivery(Id(7), 1, keyDigest, publicKey, [1, 2, 3]));
        Assert.False(intent.VerifyDelivery(Guid.Empty, 1, keyDigest, publicKey, proof));
        Assert.Throws<ArgumentException>(() => Create(scope: Scope with { DeviceId = Guid.Empty }));
        Assert.Throws<ArgumentException>(() => Create(id: Guid.Empty));
        Assert.Throws<ArgumentException>(() => Create(captureRevision: 0));
        Assert.Throws<ArgumentException>(() => Create(expectedVersion: 1));
        Assert.Throws<ArgumentException>(() => Create(captured: End.AddTicks(-1)));
        Assert.Throws<ArgumentException>(() => Create(intervals: []));
        Assert.Throws<ArgumentException>(() => Create(intervals: Segments.Reverse()));
        Assert.Throws<ArgumentException>(() => Create(intervals: [Segments[0], Segments[0]]));
        Assert.Throws<ArgumentException>(() => Create(intervals: [Segments[0] with { Kind = TimeKind.Order }]));
        Assert.Throws<ArgumentException>(() => Create(intervals: [Segments[0] with { Start = Start.AddTicks(-1) }]));
        Assert.Throws<ArgumentException>(() => Create(intervals: Enumerable.Repeat(Segments[0], OwnAttendanceOperation.MaxIntervals + 1)));
    }
}
