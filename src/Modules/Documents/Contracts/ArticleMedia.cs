using System.Text.Json.Serialization;

namespace CraftOS.Documents.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewArticleFile(string? Name, string? Format, string? Attribution, byte[]? Content);
public sealed record ArticleMedia(Guid Id, Guid VariantId, string Name, string Format, string Attribution,
    string Digest, int Size, DateTime OccurredAt);
public sealed record ArticleMediaPage(ArticleMedia[] Items, Guid? Next);
public sealed record ArticleDownload(string Name, string ContentType, byte[] Content);

public interface IVariantMedia
{
    Task<ArticleMediaPage> List(Guid tenantId, Guid variantId, Guid? after, CancellationToken ct);
    Task<ArticleMedia> Add(Guid tenantId, Guid variantId, NewArticleFile input, CancellationToken ct);
    Task<ArticleDownload> Read(Guid tenantId, Guid variantId, Guid id, CancellationToken ct);
    Task Withdraw(Guid tenantId, Guid variantId, Guid id, CancellationToken ct);
}
