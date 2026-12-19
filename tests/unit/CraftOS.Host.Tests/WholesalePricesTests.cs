using System.Net;
using System.Text;
using System.Text.Json;
using CraftOS.Integrations;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class WholesalePricesTests
{
    private static readonly Uri Url = new("https://wholesale.example.invalid/v1/price");
    private static readonly WholesaleRequest Input = new(Guid.NewGuid(), "CUSTOMER-4", "A-17", "STD", "12", "MTR", "EUR");
    private static readonly WholesaleResponse Response = new(Input, new(2026, 12, 19, 11, 30, 0, DateTimeKind.Utc),
        "BUND", 2, "32.50", "25");

    private sealed class Partner(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            send(request, ct);
    }

    private static string Encode(WholesaleResponse reply) => JsonSerializer.Serialize(reply, JsonSerializerOptions.Web);

    private static HttpResponseMessage Reply(string json, string mime = "application/json") =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, mime) };

    private static async Task<WholesaleResponse?> Fetch(string json, string mime = "application/json")
    {
        using var client = new HttpClient(new Partner((_, _) => Task.FromResult(Reply(json, mime))))
            { MaxResponseContentBufferSize = 16384 };
        return await WholesalePrices.Fetch(client, Url, "test-credential", Input, CancellationToken.None);
    }

    [Fact]
    public async Task PostsOnlyTheSupplierSpecificQuestionAndMatchesTheReply()
    {
        using var client = new HttpClient(new Partner(async (message, ct) =>
        {
            Assert.Equal(Url, message.RequestUri);
            Assert.Equal(HttpMethod.Post, message.Method);
            Assert.Equal("Bearer", message.Headers.Authorization?.Scheme);
            Assert.Equal("test-credential", message.Headers.Authorization?.Parameter);
            Assert.True(message.Headers.CacheControl?.NoStore);
            var text = await Assert.IsAssignableFrom<HttpContent>(message.Content).ReadAsStringAsync(ct);
            using var json = JsonDocument.Parse(text);
            Assert.Equal(new[] { "account", "article", "currency", "quantity", "requestId", "unit", "variant" },
                json.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.Equal(Input, JsonSerializer.Deserialize<WholesaleRequest>(text, JsonSerializerOptions.Web));
            return Reply(Encode(Response));
        }));
        Assert.Equal(Response, await WholesalePrices.Fetch(client, Url, "test-credential", Input, CancellationToken.None));
        Assert.Null(client.DefaultRequestHeaders.Authorization);
    }

    [Fact]
    public async Task RejectsWrongCustomerWrongReferenceAndAmbiguousPayload()
    {
        foreach (var request in new[] { Input with { RequestId = Guid.NewGuid() }, Input with { Account = "CUSTOMER-5" },
                     Input with { Article = "OTHER" }, Input with { Currency = "USD" }, Input with { Quantity = "2" } })
            Assert.Null(await Fetch(Encode(Response with { Request = request })));
        var valid = Encode(Response);
        Assert.Null(await Fetch(valid, "text/plain"));
        foreach (var body in new[] { "null", "{}", "{", valid.Replace("00Z", "00"), valid.Replace("00Z", "00+02:00"),
                     valid.Replace("\"25\"", "null"), valid.Replace("\"32.50\"", "32.50"),
                     valid.Insert(1, "\"available\":\"400\","), valid.Insert(1, "\"extra\":2,") })
            Assert.Null(await Fetch(body));
        await Assert.ThrowsAsync<HttpRequestException>(() => Fetch(new string(' ', 16385)));
    }

    [Theory]
    [InlineData("http://partner.example.invalid/prices")]
    [InlineData("https://localhost/prices")]
    [InlineData("https://127.0.0.1/prices")]
    [InlineData("https://user@partner.example.invalid/prices")]
    [InlineData("https://partner.example.invalid/prices?secret=test")]
    [InlineData("https://partner.example.invalid/prices#other")]
    public void OnlyUsesTheConfiguredHttpsEndpoint(string address) =>
        Assert.False(WholesalePrices.ValidEndpoint(new Uri(address)));
}
