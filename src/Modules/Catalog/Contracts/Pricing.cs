using System.Text.Json.Serialization;

namespace CraftOS.Catalog.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewBasis(string? Unit, string? Currency);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewPack(string? Code, string? Factor);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PriceTerms(DateOnly ValidFrom, string? Currency, string? Pack, int Quantity, string? Amount, string? Discount);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PublishPrice(string? Kind, string? Supplier, long Revision, PriceTerms? Terms, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SupplierQuote(string? Number, string? VariantCode, PriceTerms? Terms);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApplyList(Guid RequestId, string? Supplier, string? Reference, SupplierQuote[]? Lines);

public sealed record PriceRights(bool EditUnits, bool ReadSale, bool EditSale, bool ReadPurchase,
    bool EditPurchase, bool ImportPurchase);
public sealed record PackView(string Code, string Factor);
public sealed record PriceSetup(Guid VariantId, string? Unit, string? Currency, PackView[] Packs,
    SupplyCode[] Suppliers, PriceRights Rights);
public sealed record PriceView(Guid Id, Guid VariantId, string Kind, string? Supplier, long Revision,
    DateOnly ValidFrom, string Currency, string Unit, string Pack, string Factor, int Quantity, string BaseQuantity,
    string Amount, string Discount, string NetAmount, string UnitNet, string Rule,
    string Reason, Guid? ImportId, DateTime OccurredAt);
public sealed record PricePage(PriceView[] Items, long? BeforeRevision);
public sealed record PriceComparison(DateOnly On, PriceView[] Items);
public sealed record ListReceipt(Guid RequestId, string Supplier, Guid[] PriceIds);

public interface ICatalogPricing
{
    Task<PriceSetup> Setup(Guid tenantId, Guid variantId, CancellationToken ct);
    Task<PriceSetup> Configure(Guid tenantId, Guid variantId, NewBasis input, CancellationToken ct);
    Task<PriceSetup> AddPack(Guid tenantId, Guid variantId, NewPack input, CancellationToken ct);
    Task<PriceView> Publish(Guid tenantId, Guid variantId, PublishPrice input, CancellationToken ct);
    Task<PricePage> History(Guid tenantId, Guid variantId, string kind, string? supplier, long? beforeRevision,
        CancellationToken ct);
    Task<PriceComparison> Compare(Guid tenantId, Guid variantId, string kind, DateOnly on, CancellationToken ct);
    Task<ListReceipt> Import(Guid tenantId, ApplyList input, CancellationToken ct);
}
