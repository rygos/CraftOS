using CraftOS.Documents.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class DocumentEndpoints
{
    public static void MapDocuments(this IEndpointRouteBuilder endpoints)
    {
        var tenant = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}").WithMetadata(new AccountAccess());
        var projects = tenant.MapGroup("/projects/customers/{customerId:guid}/projects").WithTags("Projects");
        projects.MapGet("", (Guid tenantId, Guid customerId, Guid? after, IProjectDirectory service, CancellationToken ct) =>
            service.List(tenantId, customerId, after, ct));
        projects.MapPost("", (Guid tenantId, Guid customerId, NewProject input, IProjectDirectory service, CancellationToken ct) =>
            service.Create(tenantId, customerId, input, ct));

        var root = tenant.MapGroup("/documents").WithTags("Documents");
        root.MapGet("", (Guid tenantId, Guid? customerId, Guid? propertyId, Guid? projectId, Guid? equipmentId,
            string? subject, bool? intake, Guid? after, IDocuments service, CancellationToken ct) =>
            service.List(tenantId, customerId, propertyId, projectId, equipmentId, subject, intake == true, after, ct));
        root.MapPost("", (Guid tenantId, UploadDocument input, IDocuments service, CancellationToken ct) =>
            service.Upload(tenantId, input, ct)).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(5700000));
        root.MapGet("/reminders", (Guid tenantId, Guid? after, IDocuments service, CancellationToken ct) =>
            service.Reminders(tenantId, after, ct));
        var entry = root.MapGroup("/{id:guid}");
        entry.MapGet("", (Guid tenantId, Guid id, bool? intake, IDocuments service, CancellationToken ct) =>
            service.Read(tenantId, id, ct, intake == true));
        entry.MapPost("/retry", (Guid tenantId, Guid id, IDocuments service, CancellationToken ct) =>
            service.Retry(tenantId, id, ct));
        entry.MapPost("/classification", (Guid tenantId, Guid id, ClassifyDocument input, IDocuments service, CancellationToken ct) =>
            service.Classify(tenantId, id, input, ct));
        entry.MapPost("/complete", (Guid tenantId, Guid id, CompleteDocument input, IDocuments service, CancellationToken ct) =>
            service.Complete(tenantId, id, input, ct));
        entry.MapGet("/preview", async (Guid tenantId, Guid id, IDocuments service, CancellationToken ct) =>
        {
            var file = await service.Download(tenantId, id, ct);
            if (file.ContentType != "text/plain; charset=utf-8") return Results.NotFound();
            var text = System.Text.Encoding.UTF8.GetString(file.Content);
            var length = Math.Min(4000, text.Length);
            if (length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
            return Results.Ok(new { text = text[..length], truncated = length < text.Length });
        });
        entry.MapGet("/content", (Guid tenantId, Guid id, IDocuments service, HttpContext context, CancellationToken ct) =>
            Download(tenantId, id, null, service, context, ct));
        var versions = entry.MapGroup("/versions");
        versions.MapGet("", (Guid tenantId, Guid id, long? before, IDocuments service, CancellationToken ct) =>
            service.History(tenantId, id, before, ct));
        versions.MapPost("", (Guid tenantId, Guid id, SubmitVersion input, IDocuments service, CancellationToken ct) =>
            service.Submit(tenantId, id, input, ct)).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(5700000));
        var version = versions.MapGroup("/{versionId:guid}");
        version.MapPost("/retry", (Guid tenantId, Guid id, Guid versionId, IDocuments service, CancellationToken ct) =>
            service.Retry(tenantId, id, ct, versionId));
        version.MapGet("/content", (Guid tenantId, Guid id, Guid versionId, IDocuments service, HttpContext context, CancellationToken ct) =>
            Download(tenantId, id, versionId, service, context, ct));
        version.MapGet("/ocr", (Guid tenantId, Guid id, Guid versionId, IDocuments service, CancellationToken ct) =>
            service.Text(tenantId, id, versionId, false, ct));
        version.MapPost("/ocr", (Guid tenantId, Guid id, Guid versionId, IDocuments service, CancellationToken ct) =>
            service.Text(tenantId, id, versionId, true, ct));
    }

    private static async Task<IResult> Download(Guid tenantId, Guid id, Guid? versionId, IDocuments service,
        HttpContext context, CancellationToken ct)
    {
        var file = await service.Download(tenantId, id, ct, versionId);
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
        return TypedResults.File(file.Content, file.ContentType, file.Name);
    }
}
