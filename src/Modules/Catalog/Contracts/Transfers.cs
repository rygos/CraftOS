namespace CraftOS.Catalog.Contracts.V1;

public sealed record ArticleRecord(int Line, string Number, string Name, string Manufacturer, string ManufacturerName,
    string MakerNumber, string Group, string GroupName);
public sealed record ArticleExport(ArticleRecord[] Records, Guid? Next);
public sealed record ArticleIssue(int Line, string Code);
public sealed record ArticleImport(int Created, int Matched, int Manufacturers, int Groups, ArticleIssue[] Issues);

public interface ICatalogTransfers
{
    Task<ArticleExport> ExportArticles(Guid tenantId, Guid? after, CancellationToken ct);
    Task<ArticleImport> ImportArticles(Guid tenantId, ArticleRecord[] rows,
        Func<ArticleImport, bool> approve, CancellationToken ct);
}
