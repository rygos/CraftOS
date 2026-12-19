using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CraftOS.Integrations;

public sealed record WholesaleRequest(Guid RequestId, string Account, string Article, string Variant,
    string Quantity, string Unit, string Currency);
public sealed record WholesaleResponse(WholesaleRequest Request, DateTime AsOf, string Pack,
    int PriceQuantity, string NetPrice, string Available);

public static class WholesalePrices
{
    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 4
    };

    public static bool ValidEndpoint(Uri endpoint) => endpoint.IsAbsoluteUri && endpoint.Scheme == "https" &&
        endpoint.UserInfo.Length == 0 && endpoint.Query.Length == 0 && endpoint.Fragment.Length == 0 &&
        !endpoint.IsLoopback && endpoint.IsWellFormedOriginalString();

    public static async Task<WholesaleResponse?> Fetch(HttpClient client, Uri endpoint, string token,
        WholesaleRequest request, CancellationToken ct)
    {
        if (!ValidEndpoint(endpoint) || request.RequestId == Guid.Empty || string.IsNullOrWhiteSpace(request.Account) ||
            string.IsNullOrWhiteSpace(token)) throw new HttpRequestException();
        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        message.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true, NoCache = true };
        message.Content = JsonContent.Create(request, options: Wire);
        using var response = await client.SendAsync(message, ct);
        if (response.StatusCode != HttpStatusCode.OK) throw new HttpRequestException();
        if (response.Content.Headers.ContentType?.MediaType != "application/json") return null;
        try
        {
            var body = await response.Content.ReadAsByteArrayAsync(ct);
            var result = JsonSerializer.Deserialize<WholesaleResponse>(body, Wire);
            return result?.Request == request && result.AsOf.Kind == DateTimeKind.Utc ? result : null;
        }
        catch (JsonException) { return null; }
    }
}
