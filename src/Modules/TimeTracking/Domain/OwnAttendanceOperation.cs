using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CraftOS.TimeTracking;

// Immutable, typed own-attendance intent. A digest or proof is not an
// authorization: the receiving host must bind these values to its current
// authenticated actor, verified device history and current action rights.
public readonly record struct AttendanceDeviceScope(Guid TenantId, Guid CompanyId, Guid UserId,
    Guid MembershipId, Guid DeviceId);

public sealed class OwnAttendanceOperation
{
    public const int MaxIntervals = 128;

    public AttendanceDeviceScope Scope { get; }
    public Guid OperationId { get; }
    public long CaptureGrantRevision { get; }
    public long ExpectedVersion { get; }
    public DateTimeOffset CapturedAt { get; }
    public DateTimeOffset Start { get; }
    public DateTimeOffset End { get; }
    public IReadOnlyList<TimeInterval> Intervals { get; }

    public OwnAttendanceOperation(AttendanceDeviceScope scope, Guid operationId, long captureGrantRevision,
        long expectedVersion, DateTimeOffset capturedAt, DateTimeOffset start, DateTimeOffset end,
        IEnumerable<TimeInterval> intervals)
    {
        if (scope.TenantId == Guid.Empty || scope.CompanyId == Guid.Empty || scope.UserId == Guid.Empty ||
            scope.MembershipId == Guid.Empty || scope.DeviceId == Guid.Empty || operationId == Guid.Empty ||
            captureGrantRevision <= 0 || expectedVersion != 0 || end <= start || capturedAt < end)
            throw new ArgumentException("Ungültige gebundene Anwesenheitszeit.");
        ArgumentNullException.ThrowIfNull(intervals);
        var entries = intervals.Take(MaxIntervals + 1).ToArray();
        if (entries.Length is 0 or > MaxIntervals ||
            entries.Any(i => i.Kind is not (TimeKind.Work or TimeKind.Travel or TimeKind.Break)))
            throw new ArgumentException("Nur begrenzte eigene Arbeits-, Fahrt- und Pausenabschnitte sind zulässig.");
        // The operation has exactly one canonical interval order. Do not silently sort
        // or collapse overlapping/duplicate entries into a different original intent.
        var previous = start;
        foreach (var entry in entries)
        {
            if (entry.Start < previous || entry.End <= entry.Start || entry.End > end)
                throw new ArgumentException("Ungültige Reihenfolge oder Grenze der Anwesenheitsabschnitte.");
            previous = entry.End;
        }
        _ = ShiftIntervals.Summarize(start, end, entries);
        Scope = scope;
        OperationId = operationId;
        CaptureGrantRevision = captureGrantRevision;
        ExpectedVersion = expectedVersion;
        CapturedAt = capturedAt.ToUniversalTime();
        Start = start.ToUniversalTime();
        End = end.ToUniversalTime();
        Intervals = Array.AsReadOnly(entries.Select(i =>
            new TimeInterval(i.Kind, i.Start.ToUniversalTime(), i.End.ToUniversalTime())).ToArray());
    }

    // Only the immutable typed operation participates. A new session or grant
    // permits a fresh transport proof, not a new operation identity or digest.
    public byte[] CanonicalBytes()
    {
        var value = new StringBuilder("CraftOS mobile own-attendance operation v1\n");
        value.Append(CultureInfo.InvariantCulture,
            $"{Scope.TenantId:D}/{Scope.CompanyId:D}/{Scope.UserId:D}/{Scope.MembershipId:D}/{Scope.DeviceId:D}\n");
        value.Append(CultureInfo.InvariantCulture, $"{OperationId:D}/{CaptureGrantRevision}/{ExpectedVersion}\n");
        value.Append(CultureInfo.InvariantCulture, $"{CapturedAt.UtcTicks}/{Start.UtcTicks}/{End.UtcTicks}/{Intervals.Count}");
        foreach (var interval in Intervals)
            value.Append(CultureInfo.InvariantCulture, $"\n{interval.Kind}/{interval.Start.UtcTicks}/{interval.End.UtcTicks}");
        return Encoding.ASCII.GetBytes(value.ToString());
    }

    public byte[] Digest() => SHA256.HashData(CanonicalBytes());

    public byte[] DeliveryProofBytes(Guid sessionId, long currentGrantRevision)
    {
        if (sessionId == Guid.Empty || currentGrantRevision < CaptureGrantRevision)
            throw new ArgumentException("Ungültiger Sitzungs- oder Freigabestand.");
        return Encoding.ASCII.GetBytes(FormattableString.Invariant(
            $"CraftOS mobile own-attendance delivery v1\n{sessionId:D}/{currentGrantRevision}\n{Convert.ToHexString(Digest())}"));
    }

    // The expected digest must come from the server's locked device journal,
    // never from the wire. This verifies only the signature and its exact
    // key binding, not grant expiry, revocation, actual capture time or rights.
    public bool VerifyDelivery(Guid sessionId, long currentGrantRevision, ReadOnlySpan<byte> expectedKeyDigest,
        ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> signature)
    {
        if (sessionId == Guid.Empty || currentGrantRevision < CaptureGrantRevision ||
            expectedKeyDigest.Length != 32 || publicKey.Length != 91 || signature.Length is < 8 or > 72 ||
            !CryptographicOperations.FixedTimeEquals(expectedKeyDigest, SHA256.HashData(publicKey)))
            return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(publicKey, out var consumed);
            return consumed == publicKey.Length &&
                key.ExportParameters(false).Curve.Oid.Value == ECCurve.NamedCurves.nistP256.Oid.Value &&
                key.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(publicKey) &&
                key.VerifyData(DeliveryProofBytes(sessionId, currentGrantRevision), signature, HashAlgorithmName.SHA256,
                    DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (CryptographicException) { return false; }
        catch (ArgumentException) { return false; }
    }
}
