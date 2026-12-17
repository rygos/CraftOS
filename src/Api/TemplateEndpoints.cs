using CraftOS.Documents.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class TemplateEndpoints
{
    public static void MapTemplates(this IEndpointRouteBuilder endpoints)
    {
        var root = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/documents/companies/{companyId:guid}/templates")
            .WithMetadata(new AccountAccess()).WithTags("Documents");
        root.MapGet("", (Guid tenantId, Guid companyId, Guid? after, IForms service, CancellationToken ct) =>
            service.List(tenantId, companyId, after, ct));
        root.MapGet("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, IForms service, CancellationToken ct) =>
            service.Read(tenantId, companyId, id, ct));
        root.MapPost("", (Guid tenantId, Guid companyId, PublishForm input, IForms service, CancellationToken ct) =>
            service.Publish(tenantId, companyId, input, ct));
        root.MapPost("/fields", (Guid tenantId, Guid companyId, PublishField input, IForms service, CancellationToken ct) =>
            service.Field(tenantId, companyId, input, ct));
        root.MapPost("/{id:guid}/pdf", async (Guid tenantId, Guid companyId, Guid id, PrintForm input, IForms service,
            HttpContext context, CancellationToken ct) =>
        {
            var file = await service.Print(tenantId, companyId, id, input, ct);
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
            return TypedResults.File(file.Content, file.ContentType, file.Name);
        });
    }
}
