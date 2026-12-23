using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CraftOS.Scheduling;

internal sealed class ProviderFailure(string status = "unavailable") : Exception
{
    internal string Status => status;
}

internal sealed class CalendarWire(CalendarProfile profile, Func<bool, CancellationToken, Task> confirm)
{
    internal CalendarProfile Profile => profile;
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ActivityHeadersPropagator = null,
        ConnectTimeout = TimeSpan.FromSeconds(2), MaxConnectionsPerServer = 4, MaxResponseHeadersLength = 12,
        PooledConnectionLifetime = TimeSpan.FromMinutes(2)
    }) { MaxResponseContentBufferSize = 131072, Timeout = TimeSpan.FromSeconds(4) };

    internal static bool Text(string? value, int limit) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= limit && value.All(c => !char.IsControl(c));
    internal static bool Opaque(string? value) => Text(value, 512) &&
        value!.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '=' or '+');
    internal static string? Field(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var item) &&
        item.ValueKind == JsonValueKind.String ? item.GetString() : null;
    internal static JsonElement Property(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var item) ? item : default;

    internal static string Query(Dictionary<string, string> values) => string.Join('&',
        values.Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));

    internal static string Authorize(CalendarProfile profile, CalendarSecrets pending)
    {
        var parameters = new Dictionary<string, string>
        {
            ["response_type"] = "code", ["client_id"] = profile.ClientId, ["redirect_uri"] = profile.Redirect,
            ["state"] = pending.State!, ["code_challenge_method"] = "S256",
            ["code_challenge"] = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(pending.Verifier!))),
            ["scope"] = profile.Google ? profile.Scope : profile.Scope + " offline_access",
            ["prompt"] = "consent"
        };
        if (profile.Google)
        {
            parameters["access_type"] = "offline";
            parameters["include_granted_scopes"] = "false";
        }
        var url = profile.Google ? profile.Endpoint("accounts.google.com", "/o/oauth2/v2/auth") :
            profile.Endpoint("login.microsoftonline.com", $"/{profile.Directory:D}/oauth2/v2.0/authorize");
        return url.AbsoluteUri + "?" + Query(parameters);
    }

    internal async Task<CalendarSecrets> Tokens(CalendarSecrets prior, string? code, CancellationToken ct)
    {
        var form = new Dictionary<string, string>
        {
            ["client_id"] = profile.ClientId, ["client_secret"] = profile.ClientSecret
        };
        if (code is not null)
        {
            if (!Text(code, 4096) || !Text(prior.Verifier, 128)) throw new ProviderFailure("reconnect");
            form["grant_type"] = "authorization_code";
            form["code"] = code;
            form["redirect_uri"] = profile.Redirect;
            form["code_verifier"] = prior.Verifier!;
        }
        else
        {
            if (!Text(prior.Refresh, 8192)) throw new ProviderFailure("reconnect");
            form["grant_type"] = "refresh_token";
            form["refresh_token"] = prior.Refresh!;
            if (!profile.Google) form["scope"] = profile.Scope + " offline_access";
        }
        var url = profile.Google ? profile.Endpoint("oauth2.googleapis.com", "/token") :
            profile.Endpoint("login.microsoftonline.com", $"/{profile.Directory:D}/oauth2/v2.0/token");
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };
        var body = await Send(request, ct);
        var granted = (Field(body, "scope") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var scopes = granted.Where(s => profile.Google || s != "offline_access").ToArray();
        if (scopes.Length != 1 || scopes[0] != profile.Scope && (profile.Google || scopes[0] != "Calendars.ReadWrite"))
            throw new ProviderFailure("scope");
        var access = Field(body, "access_token");
        var refresh = Field(body, "refresh_token") ?? (code is null ? prior.Refresh : null);
        var expires = Property(body, "expires_in");
        if (!string.Equals(Field(body, "token_type"), "Bearer", StringComparison.OrdinalIgnoreCase) ||
            !Text(access, 8192) || access!.Any(char.IsWhiteSpace) || !Text(refresh, 8192) ||
            expires.ValueKind != JsonValueKind.Number || !expires.TryGetInt32(out var duration) || duration is < 1 or > 86400)
            throw new ProviderFailure("reconnect");
        return new() { Access = access, Refresh = refresh, ExpiresUtc = DateTime.UtcNow.AddSeconds(duration) };
    }

    internal async Task<JsonElement> Exchange(string path, string credential, object? body, CancellationToken ct)
    {
        var address = profile.Endpoint(profile.Google ? "www.googleapis.com" : "graph.microsoft.com", path);
        using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, address);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
        if (!profile.Google) request.Headers.Add("Prefer", "IdType=\"ImmutableId\", outlook.timezone=\"UTC\"");
        if (body is not null)
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return await Send(request, ct, creating: body is not null);
    }

    private async Task<JsonElement> Send(HttpRequestMessage request, CancellationToken ct, bool creating = false)
    {
        await confirm(creating, ct);
        request.Headers.Accept.Add(new("application/json"));
        try
        {
            using var response = await Client.SendAsync(request, ct);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new ProviderFailure("revoked");
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                throw new ProviderFailure("missing");
            if (response.StatusCode == HttpStatusCode.Conflict) throw new ProviderFailure("duplicate");
            if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase))
                throw new ProviderFailure();
            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            using var parsed = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 12, AllowDuplicateProperties = false });
            var body = parsed.RootElement;
            if (response.StatusCode == HttpStatusCode.BadRequest && Field(body, "error") == "invalid_grant")
                throw new ProviderFailure("revoked");
            if (response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.Created) ||
                body.ValueKind != JsonValueKind.Object || Property(body, "error").ValueKind != JsonValueKind.Undefined)
                throw new ProviderFailure();
            return body.Clone();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new ProviderFailure(); }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException)
        {
            throw new ProviderFailure();
        }
    }
}
