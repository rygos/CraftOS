using System.Net;
using System.Text;
using System.Text.Json;
using CraftOS.Integrations;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class TradeAdaptersTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);
    private static TradeRequest Request(TradeProfile profile, string release = "1.0") =>
        new(Guid.NewGuid(), TradeAdapters.Contract, release, profile.Standard, "HK100", "4711",
            "A-12", "M-12", "WAND", "PCE", null);

    private static TradeResponse Replace(TradeResponse example, string match, string replacement)
    {
        var before = Encoding.UTF8.GetString(example.Content);
        Assert.Contains(match, before);
        return example with { Content = Encoding.UTF8.GetBytes(before.Replace(match, replacement, StringComparison.Ordinal)) };
    }

    [Fact]
    public void UntrustedCatalogXmlIsBoundedBeforeBuildingATree()
    {
        foreach (var input in new[]
                 {
                     "<!DOCTYPE BMECAT [<!ENTITY x SYSTEM 'file:///denied'>]><BMECAT>&x;</BMECAT>",
                     string.Concat(Enumerable.Repeat("<a>", 20)) + string.Concat(Enumerable.Repeat("</a>", 20)),
                     "<?xml-stylesheet href='bad'?><BMECAT/>",
                     "<BMECAT>" + string.Concat(Enumerable.Repeat("<a/>", 160000)) + "</BMECAT>"
                 })
        {
            var result = SupplierCatalog.Read("bmecat", Encoding.UTF8.GetBytes(input)).Sheet;
            Assert.Equal("bme-xml", Assert.Single(result.Issues).Code);
            Assert.Empty(result.Articles);
        }
    }

    [Fact]
    public void ReleasesArePerProfileAndEveryReplyIsCorrelated()
    {
        foreach (var profile in new[] { TradeAdapters.Masterdata, TradeAdapters.Shk, TradeAdapters.Open,
                     TradeAdapters.Ugl, TradeAdapters.Oci, TradeAdapters.Configurator, TradeAdapters.Edi })
        {
            var request = Request(profile) with { Order = "UNB'UNH'BGM+220+O1+9'" };
            var reply = TestTradePartner.Respond(profile, request, Now, null);
            Assert.True(TradeAdapters.Matches(profile, request, reply));
            foreach (var different in new[]
                     {
                         reply with { RequestId = Guid.NewGuid() }, reply with { Contract = "craftos.trade/2" },
                         reply with { Standard = "other" }, reply with { Release = "1.3" },
                         reply with { Account = "HK200" }, reply with { Partner = "4712" },
                         reply with { Test = false }, reply with { Reference = "" },
                         reply with { Content = [] }, reply with { Content = new byte[TradeAdapters.Limit + 1] },
                         reply with { MediaType = "text/html" }
                     })
                Assert.False(TradeAdapters.Matches(profile, request, different));
        }
        foreach (var version in new[] { "0.9", "2.0", "1.01", " 1.2", "1", "1.0-beta", null })
            Assert.False(TradeAdapters.Compatible(version));
    }

    private sealed class Partner(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken ct) =>
            send(message, ct);
    }

    [Fact]
    public async Task ConfiguredEndpointCanUpgradeAndRollBackWithoutChangingAnImport()
    {
        var endpoint = new Uri("https://trade.example.invalid/catalog");
        var profile = TradeAdapters.Oci;
        var sent = 0;
        using var client = new HttpClient(new Partner(async (message, ct) =>
        {
            Assert.Equal(endpoint, message.RequestUri);
            Assert.Equal(HttpMethod.Post, message.Method);
            Assert.Equal("Bearer", message.Headers.Authorization?.Scheme);
            Assert.True(message.Headers.CacheControl?.NoStore);
            var text = await Assert.IsAssignableFrom<HttpContent>(message.Content).ReadAsStringAsync(ct);
            var input = Assert.IsType<TradeRequest>(JsonSerializer.Deserialize<TradeRequest>(text, JsonSerializerOptions.Web));
            var answer = TestTradePartner.Respond(profile, input, Now, null);
            sent++;
            var json = JsonSerializer.Serialize(answer, JsonSerializerOptions.Web);
            return new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }));
        async Task<ExternalPosition> Import(string release)
        {
            var query = Request(profile, release);
            var result = await TradeAdapters.Fetch(client, endpoint, "test-credential", query, CancellationToken.None);
            return Assert.Single(TradeCarts.Read(profile, query, result, Today).Positions);
        }
        var original = await Import("1.0");
        Assert.Equal(original, await Import("1.8.2"));
        await Assert.ThrowsAsync<InvalidDataException>(() => Import("2.0"));
        Assert.Equal(original, await Import("1.0"));
        Assert.Equal(3, sent);
    }

    [Theory]
    [InlineData("Datenblatt.txt", "Datenblatt.html")]
    [InlineData("Datenblatt.txt", "Verzeichnis/Datenblatt.txt")]
    [InlineData("text/plain", "text/html")]
    [InlineData("Montagesatz.svg", "Montagesatz.png")]
    [InlineData("M-12", "M-13")]
    [InlineData("A-12", "A-15")]
    [InlineData("\"position\":2", "\"position\":1")]
    [InlineData("\"quantity\":1", "\"quantity\":0")]
    public void IncorrectDocumentOrProductIsRejected(string match, string replacement)
    {
        var request = Request(TradeAdapters.Masterdata);
        var reply = TestTradePartner.Respond(TradeAdapters.Masterdata, request, Now, null);
        Assert.Throws<InvalidDataException>(() => TradeDocuments.Product(request, Replace(reply, match, replacement)));
    }

    [Theory]
    [InlineData("<script>1</script>")]
    [InlineData("<image href='https://example.invalid'/>")]
    [InlineData("<rect fill='url(#paint)'/>")]
    [InlineData("<circle onload='start()'/>")]
    [InlineData("<text><a>Extern</a></text>")]
    public void ActiveElementsNeverReachAnArticle(string inner)
    {
        var request = Request(TradeAdapters.Masterdata);
        var reply = TestTradePartner.Respond(TradeAdapters.Masterdata, request, Now, null);
        var svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 640 220'>" + inner + "</svg>";
        var content = JsonSerializer.SerializeToUtf8Bytes(new
        {
            supplierPid = request.Article, manufacturerPid = request.MakerNumber,
            basic = new { productShortDescr = "Montagesatz" },
            documents = new[] { new { type = "TZ", filename = "Plan.svg", mediaType = "image/svg+xml",
                content = Encoding.UTF8.GetBytes(svg) } }
        });
        Assert.Throws<InvalidDataException>(() => TradeDocuments.Product(request, reply with { Content = content }));
    }

    [Fact]
    public void DirectoriesRejectTheWrongCompanyVersionOrMethod()
    {
        foreach (var profile in new[] { TradeAdapters.Shk, TradeAdapters.Open })
        {
            var reply = TestTradePartner.Respond(profile, Request(profile), Now, null);
            Assert.Equal("4711", TradeDocuments.Company(reply).Id);
            foreach (var bad in new[]
                     {
                         Replace(reply, ">4711<", ">4712<"), Replace(reply, ">2.0<", ">3.0<"),
                         Replace(reply, "GetAllgemeineAuskunftAntwort", "AndereAntwort")
                     })
                Assert.Throws<InvalidDataException>(() => TradeDocuments.Company(bad));
        }
    }

    [Theory]
    [InlineData("ugl", "EUR04.00", "EUR05.00")]
    [InlineData("ugl", "POA", "BES")]
    [InlineData("ugl", "00000003000", "00000000000")]
    [InlineData("oci", "NEW_ITEM-PRICE[1]", "NEW_ITEM-UNIT[1]")]
    [InlineData("oci", "EUR", "USD")]
    [InlineData("oci", "4.000", "4.001")]
    [InlineData("oci", "4.000", "4.000&HOOK_URL=foreign")]
    [InlineData("opd", "1.1", "2.0")]
    [InlineData("opd", "WAND", "STD")]
    [InlineData("opd", "<QTY>2</QTY>", "")]
    [InlineData("opd", "konfiguration", "bestellung")]
    public void IncompleteCartsAndUnexpectedMessagesAreNotBookable(string id, string match, string replacement)
    {
        var profile = new[] { TradeAdapters.Ugl, TradeAdapters.Oci, TradeAdapters.Configurator }.Single(p => p.Id == id);
        var request = Request(profile);
        var result = TestTradePartner.Respond(profile, request, Now, null);
        Assert.Single(TradeCarts.Read(profile, request, result, Today).Positions);
        Assert.Throws<InvalidDataException>(() =>
            TradeCarts.Read(profile, request, Replace(result, match, replacement), Today));
    }

    [Fact]
    public void AcknowledgementsMustMatchBothEndpointsAndTheExactD01BProfile()
    {
        var order = Edifact.Order("HK100", "4711", "B123", Today, Now, [new("V-22", "2", "PCE", "13.00", Today)]);
        var request = Request(TradeAdapters.Edi) with { Order = order };
        var reply = TestTradePartner.Respond(TradeAdapters.Edi, request, Now, "declined");
        Assert.Equal(new OrderAnswer(reply.Reference, "B123", "declined"), Edifact.Answer(reply));
        foreach (var bad in new[]
                 {
                     Replace(reply, "4711:ZZ", "4712:ZZ"), Replace(reply, "HK100::92", "HK200::92"),
                     Replace(reply, "ORDRSP:D:01B", "ORDRSP:D:96A"), Replace(reply, "UNT+8", "UNT+9"),
                     Replace(reply, "RFF+ON", "RFF+VN"), Replace(reply, "+27'", "+30'")
                 })
            Assert.Throws<InvalidDataException>(() => Edifact.Answer(bad));
        Assert.Throws<InvalidDataException>(() =>
            Edifact.Order("HK100", "4711", "B123", Today, Now, [new("V+22", "2", "PCE", "13.00", Today)]));
    }
}
