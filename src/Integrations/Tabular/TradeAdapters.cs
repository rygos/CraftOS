using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CraftOS.Integrations;

public sealed record TradeProfile(string Id, string Standard, string MediaType);

public sealed record TradeRequest(Guid RequestId, string Contract, string Release, string Standard,
    string Account, string Partner, string? Article, string? MakerNumber, string? Variant, string? Unit, string? Order);
public sealed record TradeResponse(Guid RequestId, string Contract, string Release, string Standard,
    string Account, string Partner, string Reference, string MediaType, byte[] Content, bool Test);

public static class TradeAdapters
{
    public const string Contract = "craftos.trade/1";
    public const int Limit = 524288;
    public static readonly TradeProfile Masterdata = new("omd", "Open Masterdata 1.0.5", "application/json");
    public static readonly TradeProfile Shk = new("shk", "SHK-Connect 2.0", "text/xml");
    public static readonly TradeProfile Open = new("open", "Open Connect 2.0", "text/xml");
    public static readonly TradeProfile Ugl = new("ugl", "UGL 4.0 PA", "text/plain");
    public static readonly TradeProfile Oci = new("oci", "OCI 4.0", "application/x-www-form-urlencoded");
    public static readonly TradeProfile Configurator = new("opd", "xi:opd 1.10", "application/xml");
    public static readonly TradeProfile Edi = new("edi", "EDIFACT D.01B", "application/edifact");

    internal static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 12,
        AllowDuplicateProperties = false, RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    public static bool Compatible(string? release) =>
        Version.TryParse(release, out var version) && version.Major == 1 && version.ToString() == release;

    public static bool Identifier(string? id, int maximum = 48) =>
        !string.IsNullOrEmpty(id) && id.Length <= maximum && char.IsAsciiLetterOrDigit(id[0]) &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '/');

    public static bool Matches(TradeProfile profile, TradeRequest request, TradeResponse? reply) =>
        reply is { Test: true, Content.Length: > 0 and <= Limit } && Identifier(reply.Reference) &&
        request.RequestId != Guid.Empty && reply.RequestId == request.RequestId &&
        request.Contract == Contract && reply.Contract == Contract &&
        request.Standard == profile.Standard && reply.Standard == profile.Standard &&
        Compatible(request.Release) && reply.Release == request.Release &&
        reply.Account == request.Account && reply.Partner == request.Partner &&
        reply.MediaType == profile.MediaType;

    public static async Task<TradeResponse> Fetch(HttpClient client, Uri endpoint, string token,
        TradeRequest request, CancellationToken ct)
    {
        if (!WholesalePrices.ValidEndpoint(endpoint) || !Compatible(request.Release) ||
            request.Contract != Contract || string.IsNullOrWhiteSpace(token)) throw new InvalidDataException();
        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        message.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        message.Content = JsonContent.Create(request, options: Wire);
        using var response = await client.SendAsync(message, ct);
        if (response.StatusCode != HttpStatusCode.OK) throw new HttpRequestException();
        if (response.Content.Headers.ContentType?.MediaType != "application/json")
            throw new InvalidDataException();
        var body = await response.Content.ReadAsByteArrayAsync(ct);
        return JsonSerializer.Deserialize<TradeResponse>(body, Wire) ?? throw new InvalidDataException();
    }
}
