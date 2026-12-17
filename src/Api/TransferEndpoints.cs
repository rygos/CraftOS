using System.Text.Json.Serialization;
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

public sealed record TransferIssue(int Line, string Code);
public sealed record TransferCounts(int Rows, int Created, int Matched, int NewContacts = 0, int KnownContacts = 0,
    int NewLinks = 0, int KnownLinks = 0, int Manufacturers = 0, int Groups = 0);
public sealed record TransferReport(TransferCounts Counts, TransferIssue[] Issues, string? Ticket, bool Committed);
public sealed record ExportedFile(byte[] Content, string ContentType, string Name, Guid? Next);

public interface ITransfers
{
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
