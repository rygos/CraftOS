using CraftOS.Sales.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class GaebEndpoints
{
    public static void MapGaeb(this IEndpointRouteBuilder endpoints)
    {
        var gaeb = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/sales/gaeb")
            .WithMetadata(new AccountAccess()).WithTags("Sales");
        gaeb.MapGet("", (Guid tenantId, Guid companyId, Guid? after, IGaebDrafts service, CancellationToken ct) =>
            service.List(tenantId, companyId, after, ct));
        gaeb.MapPost("/preview", (Guid tenantId, GaebSource source, IGaebDrafts service, CancellationToken ct) =>
            service.Inspect(tenantId, source, ct)).WithMetadata(new RequestSizeLimitAttribute(1_400_000));
        gaeb.MapPost("", (Guid tenantId, ImportGaeb input, IGaebDrafts service, CancellationToken ct) =>
            service.Import(tenantId, input, ct)).WithMetadata(new RequestSizeLimitAttribute(1_400_000));
        gaeb.MapGet("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, long revision,
            IGaebDrafts service, CancellationToken ct) => service.Read(tenantId, companyId, id, revision, ct));
        gaeb.MapPost("/{id:guid}/revisions", (Guid tenantId, Guid id, ReviseGaeb input, IGaebDrafts service,
            CancellationToken ct) => service.Revise(tenantId, id, input, ct))
            .WithMetadata(new RequestSizeLimitAttribute(524288));
        gaeb.MapGet("/{id:guid}/file", async (Guid tenantId, Guid companyId, Guid id, long revision, int phase,
            IGaebDrafts service, HttpContext context, CancellationToken ct) =>
        {
            var file = await service.Export(tenantId, companyId, id, revision, phase, ct);
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return TypedResults.File(file, "application/xml", $"LV-{id}-{revision}.x{phase}");
        });
    }
}
