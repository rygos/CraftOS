using System.Text.Json.Serialization;

namespace CraftOS.Purchasing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TakeCart(Guid SupplierId, string? Digest, string? Warehouse, DateOnly NeededBy, bool Confirmed);
public sealed record ShopSession(Guid Id, PurchaseParty Supplier, string? ShopUrl, string HookUrl, DateTimeOffset Expires,
    bool Returned = false);

public sealed record CartQuote(Guid RequestId, int Position, string SupplierItem, string Quantity, string Unit,
    string? NetPrice, string PriceBasis, string? Title, string? Notice, string? Variant = null);
public sealed record ShopOrigin(Guid CartId, int Position, DateOnly Issued, string NetPrice, string PriceBasis,
    string? Notice, string? Protocol = null, string? Reference = null);
public sealed record CartMatch(CartQuote Quote, DemandItem? Article, string? UnitNet, string? Net, string? Problem);
public sealed record CartReview(PurchaseParty Supplier, CartMatch[] Items, string? Total);
public sealed record CartIntake(Guid CartId, DateOnly Issued, CartReview Review, DateOnly NeededBy, string? Warehouse,
    string? Protocol = null, string? Reference = null);

public interface ICartIntake
{
    Task<PurchaseParty> Partner(Guid tenant, Guid company, Guid supplier, CancellationToken ct);
    Task<CartReview> Review(Guid tenant, Guid company, PurchaseParty supplier, CartQuote[] quote, CancellationToken ct);
    Task<Guid[]> Adopt(Guid tenant, Guid company, CartIntake intake, CancellationToken ct);
}
