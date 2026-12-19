using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Purchasing;

public interface IInquiryDirectory
{
    Task<DemandLine?> OpenDemand(Guid tenant, Guid company, Guid? id, CancellationToken ct);
    Task<PurchaseParty[]> Bidders(Guid tenant, Guid company, string[] numbers, CancellationToken ct);
}

public sealed record InquiryChannel(bool Test, Func<PriceQuestion, string?, CancellationToken, Task<PriceReply?>> Ask);

public interface IInquirySources
{
    InquiryChannel? Connect(Guid tenant, Guid company, PurchaseParty supplier, bool allowTest);
}

public sealed class InquiryDesk(ITenantGate gate, IInquiryDirectory directory, IProductCatalog catalog,
    ICatalogPricing prices, IInquirySources sources, TimeProvider clock) : IPriceInquiries
{
    private sealed record Bidder(InquirySupplier Supplier, InquiryChannel? Channel, long Revision);
    private sealed record Plan(InquiryOptions Options, PackView[] Packs, Bidder[] Bidders);
    private sealed record Return(Bidder Bidder, PriceQuestion Question, PriceReply? Reply, string? Problem);

    public async Task<InquiryOptions> Options(Guid tenant, Guid company, InquiryTarget target, CancellationToken ct) =>
        (await Prepare(tenant, company, target, ct)).Options;

    private Task<Plan> Prepare(Guid tenant, Guid company, InquiryTarget target, CancellationToken ct) =>
        gate.WithActor(tenant, async actor =>
        {
            if (target.DemandId.HasValue == target.ProductId.HasValue || target.DemandId == Guid.Empty ||
                target.ProductId == Guid.Empty || target.VariantId == Guid.Empty ||
                target.DemandId.HasValue && target.VariantId.HasValue) throw Invalid();
            var demand = await directory.OpenDemand(tenant, company, target.DemandId, ct);
            var productId = demand?.Article.ProductId ?? target.ProductId ?? throw Invalid();
            var product = await catalog.Read(tenant, productId, ct);
            var variants = product.Variants.Where(v => !v.Retired)
                .Select(v => new SupplyVariant(v.Id, v.Code, v.Name)).ToArray();
            var selected = demand?.Article.Variant?.Id ?? target.VariantId;
            var variant = selected == null && demand == null ? variants.FirstOrDefault(v => v.Code == "STD") ??
                variants.FirstOrDefault() : variants.SingleOrDefault(v => v.Id == selected);
            if (target.VariantId != null && variant == null) throw Missing();
            var setup = variant == null ? null : await prices.Setup(tenant, variant.Id, ct);
            var packs = setup?.Packs ?? [];
            var problem = variant == null ? "variant" : setup?.Unit == null || setup.Currency == null ? "basis" : null;
            string? quantity = null;
            if (demand != null && problem == null)
            {
                try { quantity = InquiryRules.DemandQuantity(demand, packs); }
                catch (ModuleException error) when (error.Failure == Failure.Invalid) { problem = "unit"; }
            }

            var codes = product.Suppliers.ToDictionary(s => s.Supplier ?? throw Unavailable(), s => s.Number ?? throw Unavailable());
            var suppliers = await directory.Bidders(tenant, company, codes.Keys.ToArray(), ct);
            var bidders = suppliers.Select(party =>
            {
                var channel = sources.Connect(tenant, company, party, actor.Can("purchasing.orders.test"));
                var source = channel == null ? "missing" : channel.Test ? "test" : "partner";
                return new Bidder(new(party.Id, party.Number, party.Name, codes[party.Number], source),
                    channel, party.Revision);
            }).ToArray();
            var options = new InquiryOptions(target.DemandId, productId, product.Product.Number, product.Product.Name,
                variants, variant?.Id, setup?.Unit, setup?.Currency, quantity, problem,
                bidders.Select(b => b.Supplier).ToArray());
            return new Plan(options, packs, bidders);
        }, ct);

    private static async Task<Return> Ask(Bidder bidder, PriceQuestion question, string? testCase, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            var channel = bidder.Channel ?? throw Conflict();
            var reply = await channel.Ask(question, testCase, limit.Token);
            limit.Token.ThrowIfCancellationRequested();
            return new(bidder, question, reply, null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(bidder, question, null, "timeout");
        }
        catch (HttpRequestException)
        {
            return new(bidder, question, null, "unavailable");
        }
    }

    public async Task<InquiryComparison> Compare(Guid tenant, Guid company, AskSuppliers input, CancellationToken ct)
    {
        var ids = input.SupplierIds;
        if (input.Target == null || ids is not { Length: >= 1 and <= 8 } || ids.Contains(Guid.Empty) ||
            ids.Distinct().Count() != ids.Length || input.TestCase is not (null or "changed" or "timeout" or "expired" or "unrelated") ||
            !input.Test && input.TestCase != null) throw Invalid();
        var plan = await Prepare(tenant, company, input.Target, ct);
        var item = plan.Options;
        if (item.Problem != null || item.Unit == null || item.Currency == null) throw Conflict();
        var variant = item.Variants.Single(v => v.Id == item.VariantId);
        if (item.DemandId != null && input.Quantity != null) throw Invalid();
        var quantity = item.Quantity ?? PurchaseRules.Quantity(input.Quantity);
        var bidders = plan.Bidders.Where(b => ids.Contains(b.Supplier.Id)).ToArray();
        if (bidders.Length != ids.Length) throw Missing();
        if (bidders.Any(b => b.Channel?.Test != input.Test)) throw Conflict();

        var replies = await Task.WhenAll(bidders.Select((bidder, index) => Ask(bidder,
            new(Guid.NewGuid(), bidder.Supplier.Article, variant.Code, quantity, item.Unit, item.Currency),
            index == 0 ? input.TestCase : null, ct)));

        var current = await Prepare(tenant, company, input.Target, ct);
        if (current.Options.Problem != null || current.Options.VariantId != variant.Id ||
            current.Options.Quantity != item.Quantity || current.Options.Unit != item.Unit ||
            current.Options.Currency != item.Currency) throw Conflict();
        var now = clock.GetUtcNow();
        var answers = replies.Select(row =>
        {
            var supplier = row.Bidder.Supplier;
            if (!current.Bidders.Any(b => b.Supplier == supplier && b.Revision == row.Bidder.Revision))
                return new SupplierAnswer(row.Question.RequestId, supplier, "changed", null);
            if (row.Problem != null) return new SupplierAnswer(row.Question.RequestId, supplier, row.Problem, null);
            return InquiryRules.Evaluate(supplier, row.Question, row.Reply, plan.Packs, now);
        }).ToArray();
        return new(now, quantity, item.Unit, item.Currency, answers);
    }
}
