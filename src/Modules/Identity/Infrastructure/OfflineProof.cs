using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CraftOS.Identity.Contracts.V1;

namespace CraftOS.Identity;

public sealed record OfflinePolicy
{
    public int Hours { get; }

    public OfflinePolicy(string? configured)
    {
        if (configured is null) Hours = 72;
        else if (int.TryParse(configured, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            && value is >= 1 and <= 720) Hours = value;
        else throw new FormatException();
    }
}

internal static class OfflineProof
{
    // The session is bound to a single authenticated login. The server supplies
    // its ID, the user and the current membership, never the request body.
    internal static string Verify(OfflineScope scope, Guid device, DeviceAuthorization proof)
    {
        if (proof.PublicKey is not { Length: 91 } source || proof.Signature is not { Length: >= 8 and <= 72 } signature)
            throw new AccountException(AccountError.Invalid);
        var profile = $"{scope.TenantId:D}/{scope.CompanyId:D}/{scope.UserId:D}/{scope.MembershipId:D}/{device:D}";
        var payload = FormattableString.Invariant($"CraftOS offline v1\n{profile}\n{scope.SessionId:D}/{proof.RequestId:D}/{proof.Revision}");
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(source, out var consumed);
            if (consumed == source.Length && key.ExportParameters(false).Curve.Oid.Value == ECCurve.NamedCurves.nistP256.Oid.Value
                && key.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(source)
                && key.VerifyData(Encoding.UTF8.GetBytes(payload), signature, HashAlgorithmName.SHA256,
                    DSASignatureFormat.Rfc3279DerSequence))
                return Convert.ToHexString(SHA256.HashData(source));
        }
        catch (CryptographicException) { }
        catch (ArgumentException) { }
        throw new AccountException(AccountError.Forbidden);
    }
}
