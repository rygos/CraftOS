using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using CraftOS.Identity.Contracts.V1;

namespace CraftOS.Identity;

internal sealed record ExternalAccount(Guid UserId, string Subject, string? Login, string? Dn);

internal sealed class Provider
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public required ExternalAccount[] Accounts { get; init; }
    public string? Issuer { get; init; }
    public string? ClientId { get; init; }
    public string? ClientSecret { get; init; }
    public Uri? Endpoint { get; init; }
    public Uri? TokenEndpoint { get; init; }
    public string? Certificate { get; init; }
    public string? ActiveAttribute { get; init; }
    public string? ActiveValue { get; init; }

    internal bool Interactive => Kind is "oidc" or "saml";
    internal X509Certificate2 SigningCertificate()
    {
        var cert = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(Certificate!));
        using var key = cert.GetRSAPublicKey();
        var now = DateTime.UtcNow;
        if (key is { KeySize: >= 2048 } && cert.NotBefore.ToUniversalTime() <= now && cert.NotAfter.ToUniversalTime() > now)
            return cert;
        cert.Dispose();
        throw new AccountException(AccountError.Unauthorized);
    }

    private static bool Valid(string? value, int max = 256) => !string.IsNullOrWhiteSpace(value)
        && value.Length <= max && !value.Any(char.IsControl) && value.Trim() == value;
    private static bool Clean(Uri? url) => url is { IsAbsoluteUri: true, UserInfo: "", Query: "", Fragment: "" }
        && url.Host != "" && url.Port != 0;

    internal void Validate(bool development)
    {
        if (!Valid(Id, 32) || Id.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c != '-')
            || !Valid(Name, 80) || !Clean(Endpoint) || Accounts is not { Length: > 0 and <= 10000 }
            || Accounts.Any(a => a is null || a.UserId == Guid.Empty || !Valid(a.Subject))
            || Accounts.DistinctBy(a => a.Subject).Count() != Accounts.Length
            || Accounts.DistinctBy(a => a.UserId).Count() != Accounts.Length)
            throw new InvalidDataException();
        if (Interactive)
        {
            if (!ExternalProviders.WebAddress(Endpoint!, development) || !Valid(Issuer, 512) || !Valid(ClientId)
                || !Valid(Certificate, 16384) || Accounts.Any(a => a.Login is not null || a.Dn is not null)
                || ActiveAttribute is not null || ActiveValue is not null)
                throw new InvalidDataException();
            using var cert = SigningCertificate();
            if (Kind == "oidc")
            {
                if (!Clean(TokenEndpoint) || TokenEndpoint!.Scheme != "https" || !Valid(ClientSecret, 1024)
                    || !Uri.TryCreate(Issuer, UriKind.Absolute, out var issuer) || !Clean(issuer) || issuer.Scheme != "https")
                    throw new InvalidDataException();
            }
            else if (ClientSecret is not null || TokenEndpoint is not null) throw new InvalidDataException();
            return;
        }
        if (Kind is not ("ldap" or "ad") || Endpoint!.Scheme != "ldaps" || Endpoint.AbsolutePath is not ("" or "/") || Endpoint.Port < 1
            || Certificate is not null || Issuer is not null || ClientId is not null || ClientSecret is not null || TokenEndpoint is not null
            || Accounts.Any(a => !Valid(a.Login, 80) || !Valid(a.Dn, 1024) || !Guid.TryParseExact(a.Subject, "D", out var guid)
                || guid == Guid.Empty)
            || Accounts.DistinctBy(a => Guid.Parse(a.Subject)).Count() != Accounts.Length
            || Accounts.DistinctBy(a => a.Login, StringComparer.OrdinalIgnoreCase).Count() != Accounts.Length
            || Accounts.DistinctBy(a => a.Dn, StringComparer.OrdinalIgnoreCase).Count() != Accounts.Length)
            throw new InvalidDataException();
        if (Kind == "ldap" ? !Valid(ActiveAttribute, 64) || !Valid(ActiveValue) ||
            ActiveAttribute!.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') : ActiveAttribute is not null || ActiveValue is not null)
            throw new InvalidDataException();
    }
}

public sealed class ExternalProviders
{
    private sealed record Settings(string Origin, Provider[] Providers);
    internal string Origin { get; }
    internal Provider[] Providers { get; }
    internal Provider Find(string? id) => Providers.FirstOrDefault(p => p.Id == id)
        ?? throw new AccountException(AccountError.Unauthorized);
    internal static bool WebAddress(Uri url, bool development) => url.Scheme == "https"
        || development && url.Scheme == "http" && url.Host is "localhost" or "127.0.0.1";

    private ExternalProviders(string origin, Provider[] providers) => (Origin, Providers) = (origin, providers);

    public static ExternalProviders Read(string? path, bool development)
    {
        if (string.IsNullOrEmpty(path)) return new("", []);
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.LinkTarget is not null || file.Length is < 2 or > 1048576 ||
                !OperatingSystem.IsWindows() && (File.GetUnixFileMode(path) & ~(UnixFileMode.UserRead | UnixFileMode.UserWrite)) != 0)
                throw new InvalidDataException();
            using var input = file.OpenRead();
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                PropertyNameCaseInsensitive = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
                AllowDuplicateProperties = false
            };
            var settings = JsonSerializer.Deserialize<Settings>(input, options);
            if (settings?.Providers is not { Length: > 0 and <= 32 } || settings.Providers.Any(p => p is null)
                || !Uri.TryCreate(settings.Origin, UriKind.Absolute, out var origin) || !WebAddress(origin, development)
                || origin.UserInfo.Length != 0 || origin.Host.Length == 0 || settings.Origin != origin.GetLeftPart(UriPartial.Authority)
                || settings.Providers.DistinctBy(p => p.Id).Count() != settings.Providers.Length) throw new InvalidDataException();
            foreach (var provider in settings.Providers) provider.Validate(development);
            return new(settings.Origin, settings.Providers);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or CryptographicException
            or AccountException or InvalidDataException or FormatException or ArgumentException)
        {
            throw new InvalidOperationException("Invalid private external sign-in configuration.");
        }
    }
}
