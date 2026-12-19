using CraftOS.Integrations;
using CraftOS.Purchasing;
using CraftOS.Purchasing.Contracts.V1;

namespace CraftOS.Host;

internal sealed class InquirySources(IConfiguration configuration, IHttpClientFactory clients,
    TestSupplierMailbox mailbox, TimeProvider clock) : IInquirySources
{
    public InquiryChannel? Connect(Guid tenant, Guid company, PurchaseParty supplier, bool allowTest)
    {
        var settings = configuration.GetSection("Wholesale");
        if (!settings.Exists() && mailbox.Enabled && allowTest)
            return new(true, (question, scenario, ct) => Sample(supplier.Number, question, scenario, ct));

        var account = settings.GetSection($"{tenant:N}:{company:N}:{supplier.Id:N}");
        var customer = account["Account"];
        var token = account["Token"];
        if (!Uri.TryCreate(account["Url"], UriKind.Absolute, out var endpoint) || !WholesalePrices.ValidEndpoint(endpoint) ||
            string.IsNullOrWhiteSpace(customer) || customer.Length > 80 || customer.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(token) || token.Length > 4096 || token.Any(c => c is < '!' or > '~'))
            return null;

        return new(false, async (question, _, ct) =>
        {
            using var client = clients.CreateClient("wholesale");
            var request = new WholesaleRequest(question.RequestId, customer, question.Article, question.Variant,
                question.Quantity, question.Unit, question.Currency);
            var result = await WholesalePrices.Fetch(client, endpoint, token, request, ct);
            return result == null ? null : new PriceReply(question, result.AsOf, result.Pack,
                result.PriceQuantity, result.NetPrice, result.Available);
        });
    }

    private async Task<PriceReply?> Sample(string supplier, PriceQuestion question, string? scenario, CancellationToken ct)
    {
        if (scenario == "timeout") await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        var now = clock.GetUtcNow();
        if (scenario == "expired") now -= InquiryRules.Lifetime;
        if (scenario == "unrelated") question = question with { RequestId = Guid.NewGuid() };
        if (scenario == "changed") return new(question, now, question.Unit, 10, "29.50", "36");
        return supplier switch
        {
            "KL" => new(question, now, question.Unit, 1, "3.10", "8"),
            "NW" => new(question, now, question.Unit, 25, "87.45", "48"),
            "WH" when question is { Article: "WH-15", Unit: "MTR" } => new(question, now, "BUND", 2, "32.50", "25"),
            _ => new(question, now, question.Unit, 1, "4.20", "16")
        };
    }
}
