using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Integrations;
using CraftOS.Purchasing;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Host;

internal sealed record TradeChannel(TradeProfile Profile, string Release, string Account, string Partner,
    Uri? Endpoint, string? Token)
{
    internal string Binding => Convert.ToHexStringLower(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new { Profile.Id, Release, Account, Partner, Endpoint })));
}

internal sealed class TradeChannels(IConfiguration configuration, IHttpClientFactory clients,
    TestSupplierMailbox mailbox, TimeProvider clock)
{
    internal TradeChannel? Resolve(Guid tenant, Guid company, PurchaseParty supplier, TradeProfile profile)
    {
        if (!mailbox.Enabled) return null;
        var registry = configuration.GetSection("TradeAdapters");
        if (!registry.Exists())
        {
            var id = profile.Id switch { "shk" => "4711", "open" => "4812", _ => supplier.Number };
            return new(profile, "1.0", "HK100", id, null, null);
        }
        var adapter = registry.GetSection($"{tenant:N}:{company:N}:{supplier.Id:N}:{profile.Id}");
        var account = adapter["Account"];
        var partner = adapter["Partner"];
        var token = adapter["Token"];
        var version = adapter["Release"];
        if (adapter["Mode"] != "test" || adapter["Approved"] != "true" ||
            adapter["Contract"] != TradeAdapters.Contract || !TradeAdapters.Compatible(version) ||
            !Uri.TryCreate(adapter["Url"], UriKind.Absolute, out var url) || !WholesalePrices.ValidEndpoint(url) ||
            !TradeAdapters.Identifier(account, profile.Id == "ugl" ? 10 : 35) ||
            !TradeAdapters.Identifier(partner, profile.Id == "ugl" ? 10 : 35) ||
            string.IsNullOrWhiteSpace(token) || token.Length > 4096 || token.Any(c => c is < '!' or > '~')) return null;
        return new(profile, version!, account!, partner!, url, token);
    }

    internal async Task<TradeResponse> Exchange(TradeChannel channel, TradeRequest request, string? scenario,
        CancellationToken ct)
    {
        TradeResponse reply;
        if (channel.Endpoint == null)
        {
            reply = TestTradePartner.Respond(channel.Profile, request, clock.GetUtcNow().UtcDateTime, scenario);
        }
        else
        {
            if (scenario != null) throw Invalid();
            using var client = clients.CreateClient("trade");
            reply = await TradeAdapters.Fetch(client, channel.Endpoint, channel.Token!, request, ct);
        }
        if (!TradeAdapters.Matches(channel.Profile, request, reply)) throw new InvalidDataException();
        return reply;
    }
}
