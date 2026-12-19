using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using CraftOS.Api;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Integrations;
using CraftOS.Purchasing;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.AspNetCore.DataProtection;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Host;

internal sealed partial class TradeDesk(ITenantGate gate, RequestActor login, IProductCatalog catalog,
    ICatalogPricing prices, IInquiryDirectory directory, ICartIntake carts, IPurchaseOrders orders,
    IOrderExchange exchange, TradeChannels channels, IDataProtectionProvider protection, TimeProvider clock) : ITradeDesk
{
    private static readonly TradeProfile[] Profiles = [TradeAdapters.Masterdata, TradeAdapters.Shk, TradeAdapters.Open,
        TradeAdapters.Ugl, TradeAdapters.Oci, TradeAdapters.Configurator];

    private sealed record Source(Guid MembershipId, PurchaseParty Supplier, TradeChannel? Channel, long Revision,
        string Article, string Maker, string? Variant, string? Unit);
    private sealed record Approval(TradeQuery Query, string Binding, long Revision, Guid CartId, string Standard,
        string Reference, DateOnly Issued, CartReview Review);

    private DateOnly Today => SupplierRules.BusinessDay(clock.GetUtcNow().UtcDateTime);

    private static bool CanRead(ModuleActor actor, TradeProfile profile) =>
        profile != TradeAdapters.Masterdata || actor.Can("documents.catalog.read");

    public Task<TradeOptions> Options(Guid tenant, Guid product, CancellationToken ct) =>
        gate.WithActor(tenant, async actor =>
        {
            if (!actor.Can("purchasing.orders.test")) throw Forbidden();
            var view = await catalog.Read(tenant, product, ct);
            var articles = view.Suppliers.ToDictionary(x => x.Supplier!, x => x.Number!);
            var links = new List<TradeLink>();
            foreach (var company in actor.Companies)
            {
                var suppliers = await directory.Bidders(tenant, company.Id, articles.Keys.ToArray(), ct);
                foreach (var supplier in suppliers)
                {
                    var routes = Profiles.Where(p => CanRead(actor, p)).Select(profile =>
                    {
                        var channel = channels.Resolve(tenant, company.Id, supplier, profile);
                        return new TradeRoute(profile.Id, profile.Standard, channel?.Release, channel is { Endpoint: null });
                    }).ToArray();
                    links.Add(new(company.Id, company.Name, supplier.Id, supplier.Name, supplier.Number,
                        articles[supplier.Number], routes));
                }
            }
            return new TradeOptions(Today, links.ToArray());
        }, ct);

    private async Task<Source> Prepare(ModuleActor actor, Guid product, TradeQuery query, TradeProfile profile,
        CancellationToken ct)
    {
        if (!query.Test || !actor.Can("purchasing.orders.test") || !CanRead(actor, profile)) throw Forbidden();
        var tenant = actor.TenantId;
        var view = await catalog.Read(tenant, product, ct);
        var candidates = await directory.Bidders(tenant, query.CompanyId,
            view.Suppliers.Select(x => x.Supplier!).ToArray(), ct);
        var supplier = candidates.SingleOrDefault(x => x.Id == query.SupplierId) ?? throw Missing();
        var article = view.Suppliers.Single(x => x.Supplier == supplier.Number).Number!;
        var channel = channels.Resolve(tenant, query.CompanyId, supplier, profile);
        string? variant = null;
        string? unit = null;
        if (profile.Id is "ugl" or "oci" or "opd")
        {
            var active = view.Variants.Where(v => !v.Retired).ToArray();
            var current = profile.Id == "opd" ? active.SingleOrDefault(v => v.Id == query.VariantId)
                : active.Length == 1 ? active[0] : active.SingleOrDefault(v => v.Code == "STD");
            if (current != null)
            {
                var setup = await prices.Setup(tenant, current.Id, ct);
                variant = current.Code;
                if (setup.Currency == "EUR") unit = setup.Unit;
            }
        }
        return new(actor.MembershipId, supplier, channel, view.Product.Revision, article, view.MakerNumber, variant, unit);
    }

    private static TradeProfile Profile(TradeQuery input)
    {
        var profile = Profiles.FirstOrDefault(p => p.Id == input.Profile) ?? throw Invalid();
        if (input.VariantId.HasValue != (profile.Id == "opd") || input.VariantId == Guid.Empty ||
            input.Scenario != null && !((input.Scenario == "missing" && profile.Id == "omd") ||
                input.Scenario == "unknown" && profile.Id is "omd" or "opd" or "ugl" or "oci")) throw Invalid();
        return profile;
    }

    public async Task<TradeResult> Request(Guid tenant, Guid product, TradeQuery query, CancellationToken ct)
    {
        var profile = Profile(query);
        var source = await gate.WithActor(tenant, actor => Prepare(actor, product, query, profile, ct), ct);
        TradeResult Error(string problem) => new(profile.Standard, null, "blocked", problem);
        if (source.Channel is not { } channel) return Error("inactive");
        var cart = profile.Id is "ugl" or "oci" or "opd";
        if (cart && (source.Variant == null || source.Unit == null)) return Error("basis");
        var address = profile.Id is "shk" or "open";
        var request = new TradeRequest(Guid.NewGuid(), TradeAdapters.Contract, channel.Release, profile.Standard,
            channel.Account, channel.Partner, address ? null : source.Article, profile.Id == "omd" ? source.Maker : null,
            profile.Id == "opd" ? source.Variant : null, source.Unit, null);
        try
        {
            var reply = await channels.Exchange(channel, request, query.Scenario, ct);
            return await gate.WithActor(tenant, async actor =>
            {
                if (source != await Prepare(actor, product, query, profile, ct)) throw Conflict();
                if (address)
                {
                    var item = TradeDocuments.Company(reply);
                    return new TradeResult(profile.Standard, reply.Reference, "received", null,
                        Company: new(item.Server, item.Id, item.Name, item.Street, item.PostalCode, item.City, item.Country));
                }
                if (!cart)
                {
                    var item = TradeDocuments.Product(request, reply);
                    var parts = item.Parts.Select(x => new TradePart(x.Position, x.Number, x.Description, x.Quantity));
                    return new TradeResult(profile.Standard, reply.Reference, "received", null,
                        Product: new(item.SupplierPid, item.ManufacturerPid, item.Description, item.DataSheet,
                            item.Drawing, parts.ToArray()));
                }
                var basket = TradeCarts.Read(profile, request, reply, Today);
                return await Review(actor, product, query, source, channel, reply.Reference, basket, ct);
            }, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Error("timeout"); }
        catch (HttpRequestException) { return Error("connection"); }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or JsonException or ArgumentException)
        {
            return Error("message");
        }
    }

    private ITimeLimitedDataProtector Ticket(ModuleActor actor, Guid product) =>
        protection.CreateProtector("CraftOS.Trade.v1", actor.TenantId.ToString(), actor.MembershipId.ToString(),
            actor.UserId.ToString(), login.AccessId.ToString(), product.ToString()).ToTimeLimitedDataProtector();

    private async Task<TradeResult> Review(ModuleActor actor, Guid product, TradeQuery query, Source source,
        TradeChannel channel, string reference, ExternalBasket basket, CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var supplier = source.Supplier;
        var standard = channel.Profile.Standard;
        Guid Key(int position) => new(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { tenant, query.CompanyId, query.SupplierId, query.Profile, channel.Account,
                channel.Partner, reference, position })).AsSpan(0, 16));
        CartQuote[] quotes;
        try
        {
            quotes = basket.Positions.Select((row, i) => CartRules.Normalize(new(Key(i + 1), i + 1,
                row.Article, row.Quantity, row.Unit, row.Price, row.Basis, row.Title, null, row.Variant))).ToArray();
            CartRules.CheckAmounts(quotes);
        }
        catch (ModuleException ex) when (ex.Failure == Failure.Invalid) { throw new InvalidDataException(); }
        var review = await carts.Review(tenant, query.CompanyId, supplier, quotes, ct);
        string? proof = null;
        if (review.Total != null)
        {
            var approval = new Approval(query, channel.Binding, source.Revision, Key(0), standard, reference,
                basket.Issued, review);
            proof = Ticket(actor, product).Protect(JsonSerializer.Serialize(approval), TimeSpan.FromMinutes(10));
        }
        return new(standard, reference, "review", null, Cart: new(basket.Issued, review, proof, null));
    }

    public Task<Guid[]> Adopt(Guid tenant, Guid product, AdoptTrade command, CancellationToken ct) =>
        gate.WithActor(tenant, async actor =>
        {
            if (!command.Confirmed || command.Ticket is not { Length: > 0 and <= 500000 } || command.NeededBy < Today)
                throw Invalid();
            Approval approval;
            try
            {
                approval = JsonSerializer.Deserialize<Approval>(Ticket(actor, product).Unprotect(command.Ticket))
                    ?? throw Conflict();
            }
            catch (CryptographicException) { throw Conflict(); }
            var query = approval.Query;
            var current = await Prepare(actor, product, query, Profile(query), ct);
            if (current.Channel?.Binding != approval.Binding || current.Revision != approval.Revision ||
                current.Supplier != approval.Review.Supplier || current.Unit == null) throw Conflict();
            var intake = new CartIntake(approval.CartId, approval.Issued, approval.Review, command.NeededBy,
                command.Warehouse, approval.Standard, approval.Reference);
            return await carts.Adopt(tenant, query.CompanyId, intake, ct);
        }, ct);
}
