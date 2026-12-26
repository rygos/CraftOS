using System.Text.Json.Serialization;

namespace CraftOS.Catalog.Contracts.V1;

public sealed record DirectoryItem(Guid Id, string Number, string Name);
public sealed record CatalogPage<T>(T[] Items, Guid? Next);
public sealed record FeatureType(Guid Id, string Code, string Name, string Kind);
public sealed record ProductFeature(FeatureType Definition, string? Value);
public sealed record ProductRow(Guid Id, string Number, string Name, long Revision);
public sealed record VariantRow(Guid Id, Guid ProductId, string Code, string Name, bool Retired);
public sealed record ProductLink(Guid Id, string Number, string Code, string Name, bool Retired);
public sealed record Substitution(Guid SourceId, ProductLink Target, string Kind);
public sealed record ProductView(ProductRow Product, DirectoryItem Manufacturer, string MakerNumber, DirectoryItem Group,
    ProductFeature[] Features, SupplyCode[] Suppliers, VariantRow[] Variants, Substitution[] Links);
public sealed record CatalogRights(bool Edit, bool Approve, bool ReadMedia, bool EditMedia, bool ReadAssets, bool EditAssets, bool ReadAssemblies,
    bool Trade = false);
public sealed record ProductPage(ProductRow[] Items, Guid? Next, CatalogRights Rights);
public sealed record MarkView(Guid Id, Guid VariantId, string Barcode, string Qr, string? Batch, string? Serial);
public sealed record Identification(ProductLink Variant, MarkView Label);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegisterEntry(string? Number, string? Name, Guid? RequestId = null, long? SettingsRevision = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewFeature(string? Code, string? Name, string? Kind);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetFeature(Guid FeatureId, string? Value);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SupplyCode(string? Supplier, string? Number);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewProduct(string? Number, string? Name, Guid ManufacturerId, string? MakerNumber,
    Guid GroupId, SetFeature[]? Features, SupplyCode[]? Suppliers, Guid? RequestId = null, long? SettingsRevision = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeProduct(long Revision, string? Name, SetFeature[]? Features, SupplyCode[]? AddSuppliers);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewVariant(long Revision, string? Code, string? Name);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RetireVariant(long Revision);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApproveLink(long Revision, Guid TargetId, string? Kind);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewLabel(string? Barcode, string? Qr, string? Batch, string? Serial);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Scan(string? Kind, string? Code);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SearchProducts(string? Term, Guid? GroupId, Guid? After);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LookupNumber(string? Kind, string? Partner, string? Number);

public interface IProductCatalog
{
    Task<DirectorySeries[]> NumberSeries(Guid tenantId, CancellationToken ct);
    Task<DirectorySeriesPreview> PreviewSeries(Guid tenantId, string kind, SetDirectorySeries input, CancellationToken ct);
    Task<DirectorySeries> ConfigureSeries(Guid tenantId, string kind, SetDirectorySeries input, CancellationToken ct);
    Task<CatalogPage<DirectoryItem>> Directory(Guid tenantId, bool makers, Guid? after, CancellationToken ct);
    Task<DirectoryItem> Register(Guid tenantId, bool maker, RegisterEntry input, CancellationToken ct);
    Task<FeatureType[]> Features(Guid tenantId, Guid groupId, CancellationToken ct);
    Task<FeatureType> Define(Guid tenantId, Guid groupId, NewFeature input, CancellationToken ct);
    Task<ProductPage> Search(Guid tenantId, SearchProducts input, CancellationToken ct);
    Task<ProductView> Find(Guid tenantId, LookupNumber input, CancellationToken ct);
    Task<ProductView> Read(Guid tenantId, Guid id, CancellationToken ct);
    Task<ProductView> Add(Guid tenantId, NewProduct input, CancellationToken ct);
    Task<ProductView> Change(Guid tenantId, Guid id, ChangeProduct input, CancellationToken ct);
    Task<ProductView> AddVariant(Guid tenantId, Guid id, NewVariant input, CancellationToken ct);
    Task<ProductView> Retire(Guid tenantId, Guid id, Guid variantId, long revision, CancellationToken ct);
    Task<ProductView> Approve(Guid tenantId, Guid id, Guid variantId, ApproveLink input, CancellationToken ct);
    Task<ProductLink> Resolve(Guid tenantId, Guid variantId, bool replacement, CancellationToken ct);
    Task<MarkView> Mark(Guid tenantId, Guid variantId, NewLabel input, CancellationToken ct);
    Task<CatalogPage<MarkView>> Labels(Guid tenantId, Guid variantId, Guid? after, CancellationToken ct);
    Task<Identification> Identify(Guid tenantId, Scan input, Guid? requiredVariant, CancellationToken ct);
}
