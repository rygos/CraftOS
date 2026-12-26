using System.Text.Json.Serialization;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.CRM.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TransferFile(string? Profile, string? Format, byte[]? Content);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConfirmTransfer(TransferFile? File, string? Ticket, bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RequestExport(string? Profile, string? Format, Guid? After = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DatanormRate(string? Group, string? Discount);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DatanormInput(Guid SupplierId, Guid ManufacturerId, Guid GroupId, DateOnly ValidFrom,
    byte[]? Content, string? ListDiscount = null, DatanormRate[]? Rates = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConfirmDatanorm(DatanormInput? File, string? Ticket, bool Confirmed);

public sealed record DatanormGroup(string Code, int Count);
public sealed record DatanormReport(int Version, DateOnly? Issued, string? Currency, int Supplementary,
    DatanormGroup[] ListGroups, FeedReview? Review, TransferIssue[] Issues, string? Ticket, bool Committed,
    string? Format = null, string? Origin = null, string? Reference = null, DateOnly? Effective = null);

public sealed record TransferIssue(int Line, string Code);
public sealed record TransferCounts(int Rows, int Created, int Matched, int NewContacts = 0, int KnownContacts = 0,
    int NewLinks = 0, int KnownLinks = 0, int Manufacturers = 0, int Groups = 0);
public sealed record TransferReport(TransferCounts Counts, TransferIssue[] Issues, string? Ticket, bool Committed,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ClientNumberContinuation? NumberContinuation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DirectoryContinuation[]? CatalogContinuations = null);
public sealed record ExportedFile(byte[] Content, string ContentType, string Name, Guid? Next);

public interface ITransfers
{
    Task<DatanormReport> PreviewPrices(Guid tenantId, string profile, DatanormInput input, CancellationToken ct);
    Task<DatanormReport> CommitPrices(Guid tenantId, string profile, ConfirmDatanorm input, CancellationToken ct);
    Task<TransferReport> Preview(Guid tenantId, TransferFile file, CancellationToken ct);
    Task<TransferReport> Commit(Guid tenantId, ConfirmTransfer input, CancellationToken ct);
    Task<ExportedFile> Export(Guid tenantId, RequestExport input, CancellationToken ct);
}

public static class TransferEndpoints
{
    public static void MapTransfers(this IEndpointRouteBuilder endpoints)
    {
        var root = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/transfers")
            .WithMetadata(new AccountAccess()).WithTags("Transfers");
        foreach (var profile in new[] { "datanorm", "eldanorm", "bmecat" })
        {
            var files = root.MapGroup("/" + profile).WithMetadata(new RequestSizeLimitAttribute(5900000));
            files.MapPost("/preview", (Guid tenantId, DatanormInput body, ITransfers service, CancellationToken ct) =>
                service.PreviewPrices(tenantId, profile, body, ct));
            files.MapPost("/commit", (Guid tenantId, ConfirmDatanorm body, ITransfers service, CancellationToken ct) =>
                service.CommitPrices(tenantId, profile, body, ct));
        }
        root.MapPost("/preview", (Guid tenantId, TransferFile body, ITransfers service, CancellationToken ct) =>
            service.Preview(tenantId, body, ct)).WithMetadata(new RequestSizeLimitAttribute(1420000));
        root.MapPost("/commit", (Guid tenantId, ConfirmTransfer body, ITransfers service, CancellationToken ct) =>
            service.Commit(tenantId, body, ct)).WithMetadata(new RequestSizeLimitAttribute(1420000));
        root.MapPost("/export", async (Guid tenantId, RequestExport body, ITransfers service,
            HttpContext context, CancellationToken ct) =>
        {
            var result = await service.Export(tenantId, body, ct);
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
            if (result.Next is Guid next) context.Response.Headers["X-CraftOS-Next"] = next.ToString();
            return TypedResults.File(result.Content, result.ContentType, result.Name);
        });
    }
}
