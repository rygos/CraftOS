using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CraftOS.Context;

namespace CraftOS.Scheduling;

internal sealed class CalendarProfile
{
    internal const string Title = "CraftOS Test";
    internal const string Variable = "CRAFTOS_DEDICATED_CALENDARS_FILE";
    public required Guid Tenant { get; init; }
    public required Guid Company { get; init; }
    public required Guid Owner { get; init; }
    public required Guid Connection { get; init; }
    public required string Provider { get; init; }
    public required string CalendarId { get; init; }
    public required string ClientId { get; init; }
    public required string ClientSecret { get; init; }
    public required string Origin { get; init; }
    public required byte[] Key { get; init; }
    public byte[]? PreviousKey { get; init; }
    public Guid? Directory { get; init; }
    public int? SyntheticPort { get; init; }

    internal bool Google => Provider == "google";
    internal string Scope => Google ? "https://www.googleapis.com/auth/calendar.app.created" :
        "https://graph.microsoft.com/Calendars.ReadWrite";
    internal string Redirect => $"{Origin}/calendar-{Provider}.html";
    internal string Destination => Convert.ToHexStringLower(SHA256.HashData(
        Encoding.UTF8.GetBytes($"{Provider}/{CalendarId}")));
    internal string Binding => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        $"{Tenant:N}/{Company:N}/{Owner:N}/{Connection:N}/{Provider}/{Directory:N}/{ClientId}/{CalendarId}/{Scope}/{Redirect}/{SyntheticPort}")));
    internal CalendarTarget Target => new(Tenant, Company, Google ? CalendarProvider.Google : CalendarProvider.Outlook,
        Connection, new Guid(Convert.FromHexString(Binding[..32])));

    internal static CalendarProfile[] Read()
    {
        var path = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrEmpty(path)) return [];
        try
        {
            // Dedicated test deployments only. The regular host and the lab have no configured connection.
            if (!OperatingSystem.IsLinux() || !Path.IsPathFullyQualified(path) ||
                Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") != "Development" ||
                Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") != "Development")
                throw new InvalidDataException();
            var file = new FileInfo(path);
            const UnixFileMode writable = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            if (!file.Exists || file.LinkTarget is not null || file.Directory is not { LinkTarget: null } parent ||
                File.GetUnixFileMode(parent.FullName) != (writable | UnixFileMode.UserExecute))
                throw new InvalidDataException();
            using var stream = file.OpenRead();
            if (stream.Length is < 2 or > 32768 ||
                File.GetUnixFileMode(stream.SafeFileHandle) is not (UnixFileMode.UserRead or writable))
                throw new InvalidDataException();
            return Parse(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidDataException or JsonException or NotSupportedException)
        {
            throw ModuleException.Unavailable();
        }
    }

    internal static bool Available(ModuleActor actor)
    {
        if (!actor.Owner) return false;
        try { return Read().Any(p => p.Matches(actor, p.Company)); }
        catch (ModuleException) { return false; }
    }

    internal static CalendarProfile[] Parse(Stream stream)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = false, AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            NumberHandling = JsonNumberHandling.Strict, MaxDepth = 4
        };
        var profiles = JsonSerializer.Deserialize<CalendarProfile[]>(stream, options);
        if (profiles is not { Length: 1 or 2 } || profiles.Any(p => p is null || !p.Valid()) ||
            profiles.DistinctBy(p => p.Provider).Count() != profiles.Length ||
            profiles.DistinctBy(p => p.ClientSecret).Count() != profiles.Length ||
            profiles.DistinctBy(p => p.Connection).Count() != profiles.Length)
            throw new InvalidDataException();
        var keys = profiles.SelectMany(p => new[] { p.Key, p.PreviousKey }).OfType<byte[]>().ToArray();
        if (keys.Any(k => k.Length != 32 || k.All(b => b == 0)) ||
            keys.DistinctBy(k => Convert.ToBase64String(k)).Count() != keys.Length) throw new InvalidDataException();
        return profiles;
    }

    private bool Valid()
    {
        if (Tenant == Guid.Empty || Company == Guid.Empty || Owner == Guid.Empty || Connection == Guid.Empty ||
            Provider is not ("google" or "outlook") || Key is null || !CalendarWire.Text(ClientSecret, 1024) || ClientSecret.Any(char.IsWhiteSpace) ||
            !CalendarWire.Text(ClientId, 256) || !CalendarWire.Text(CalendarId, 512) ||
            !Uri.TryCreate(Origin, UriKind.Absolute, out var u) || u.GetLeftPart(UriPartial.Authority) != Origin ||
            u.UserInfo.Length != 0 || u.AbsolutePath != "/" || u.Query.Length != 0 || u.Fragment.Length != 0 ||
            SyntheticPort is < 1024 or > 65535) return false;
        if (SyntheticPort is not null
                ? u.Scheme != "http" || u.Host != "127.0.0.1" || u.Port < 1024 || u.Port == SyntheticPort
                : u.Scheme != "https" || u.IsLoopback) return false;
        const string suffix = "@group.calendar.google.com";
        const string appSuffix = ".apps.googleusercontent.com";
        if (Google)
            return Directory is null && ClientId.EndsWith(appSuffix, StringComparison.Ordinal)
                && ClientId.Length > appSuffix.Length && ClientId[..^appSuffix.Length].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
                && CalendarId.EndsWith(suffix, StringComparison.Ordinal) && CalendarId.Length >= suffix.Length + 8
                && CalendarId[..^suffix.Length].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
        return Directory is Guid directory && directory != Guid.Empty &&
            Guid.TryParseExact(ClientId, "D", out var app) && app != Guid.Empty &&
            CalendarId.Length >= 16 && CalendarWire.Opaque(CalendarId);
    }

    internal bool Matches(ModuleActor actor, Guid company) => actor.Owner && Tenant == actor.TenantId &&
        Owner == actor.UserId && Company == company && actor.Companies.Any(c => c.Id == company);

    internal bool Unchanged(CalendarProfile other) => Binding == other.Binding && ClientSecret == other.ClientSecret &&
        Key.AsSpan().SequenceEqual(other.Key);

    internal Uri Endpoint(string host, string path)
    {
        // Only constant provider origins and single, encoded path segments are accepted.
        var allowed = Google ? host is "accounts.google.com" or "oauth2.googleapis.com" or "www.googleapis.com"
            : host is "login.microsoftonline.com" or "graph.microsoft.com";
        if (!allowed || !path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal) ||
            path.Contains('\\') || path.Contains('#') || path.Any(char.IsControl))
            throw ModuleException.Invalid();
        return SyntheticPort is int port ? new($"https://127.0.0.1:{port}/{host}{path}") : new($"https://{host}{path}");
    }

    internal static string Random() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
}

// Plaintext exists only during a server-side operation. Never serialize this type into an API response.
internal sealed class CalendarSecrets
{
    public string? State { get; init; }
    public string? Verifier { get; init; }
    public string? Access { get; init; }
    public string? Refresh { get; init; }
    public DateTime ExpiresUtc { get; init; }

    internal byte[] Seal(CalendarProfile profile, Guid member, Guid generation)
    {
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(this);
        try
        {
            var stored = new byte[28 + plaintext.Length];
            RandomNumberGenerator.Fill(stored.AsSpan(0, 12));
            using var cipher = new AesGcm(profile.Key, 16);
            cipher.Encrypt(stored.AsSpan(0, 12), plaintext, stored.AsSpan(28), stored.AsSpan(12, 16),
                Associated(profile, member, generation));
            return stored;
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    internal static CalendarSecrets Open(CalendarProfile profile, Guid member, Guid generation, byte[]? stored)
    {
        if (stored is not { Length: > 28 and <= 32768 }) throw ModuleException.Forbidden();
        var plaintext = new byte[stored.Length - 28];
        try
        {
            foreach (var key in new[] { profile.Key, profile.PreviousKey }.OfType<byte[]>())
            {
                using var cipher = new AesGcm(key, 16);
                try
                {
                    cipher.Decrypt(stored.AsSpan(0, 12), stored.AsSpan(28), stored.AsSpan(12, 16), plaintext,
                        Associated(profile, member, generation));
                    return JsonSerializer.Deserialize<CalendarSecrets>(plaintext) ?? throw ModuleException.Forbidden();
                }
                catch (AuthenticationTagMismatchException) { }
            }
            throw ModuleException.Forbidden();
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    private static byte[] Associated(CalendarProfile profile, Guid member, Guid generation) =>
        Encoding.ASCII.GetBytes($"CraftOS.Calendar.v1/{profile.Binding}/{member:N}/{generation:N}");
}
