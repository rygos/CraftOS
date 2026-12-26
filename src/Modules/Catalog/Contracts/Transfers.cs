using System.Text.Json.Serialization;

namespace CraftOS.Catalog.Contracts.V1;

public sealed record ArticleRecord(int Line, string Number, string Name, string Manufacturer, string ManufacturerName,
    string MakerNumber, string Group, string GroupName);
public sealed record ArticleExport(ArticleRecord[] Records, Guid? Next);
public sealed record ArticleIssue(int Line, string Code);
public sealed record ArticleImport(int Created, int Matched, int Manufacturers, int Groups, ArticleIssue[] Issues,
    DirectoryContinuation[]? NumberContinuations = null);

public sealed record FeedPartner(Guid Id, string Number, string Name, long Revision);
public sealed record FeedArticle(int Line, string Number, string MakerNumber, string Name,
    string Unit, int Quantity, string Amount, bool ListPrice, string DiscountGroup, string? Discount);
public sealed record SupplierFeed(Guid SupplierId, Guid ManufacturerId, Guid GroupId, DateOnly ValidFrom,
    string Currency, string Source, string Digest, FeedArticle[] Articles,
    bool StrictIdentity = false, string? ExpectedSupplier = null);
public sealed record FeedItem(FeedArticle Article, string InternalNumber, string ProductName, long ProductRevision,
    long PriceRevision, string State, string UnitNet);
public sealed record FeedReview(FeedPartner Supplier, DirectoryItem Manufacturer, DirectoryItem Group,
    FeedItem[] Items, ArticleIssue[] Issues,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DirectoryContinuation? NumberContinuation = null);

public interface ICatalogTransfers
{
    // Approval is a side-effect-free check of the protected evidence. A failed
    // serializable write can require one fresh plan and a second approval check.
    Task<FeedReview> ImportSupply(Guid tenantId, SupplierFeed feed, Func<Task<FeedPartner>> supplier,
        Func<FeedReview, bool> approve, CancellationToken ct);
    Task<ArticleExport> ExportArticles(Guid tenantId, Guid? after, CancellationToken ct);
    Task<ArticleImport> ImportArticles(Guid tenantId, ArticleRecord[] rows,
        Func<ArticleImport, bool> approve, CancellationToken ct);
    Task<ArticleImport> ImportWithSeries(Guid tenantId, ArticleRecord[] rows,
        Func<ArticleImport, bool> approve, CancellationToken ct);
}
