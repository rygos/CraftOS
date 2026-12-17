using CraftOS.Catalog.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class PricingEndpoints
{
    public static void MapPricing(this IEndpointRouteBuilder endpoints)
    {
        var catalog = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/catalog")
            .WithMetadata(new AccountAccess()).WithTags("Catalog");
        var pricing = catalog.MapGroup("/variants/{variantId:guid}/pricing");
        pricing.MapGet("", (Guid tenantId, Guid variantId, ICatalogPricing service, CancellationToken ct) =>
            service.Setup(tenantId, variantId, ct));
        pricing.MapPost("/basis", (Guid tenantId, Guid variantId, NewBasis input, ICatalogPricing service, CancellationToken ct) =>
            service.Configure(tenantId, variantId, input, ct));
        pricing.MapPost("/packs", (Guid tenantId, Guid variantId, NewPack input, ICatalogPricing service, CancellationToken ct) =>
            service.AddPack(tenantId, variantId, input, ct));
        pricing.MapPost("/editions", (Guid tenantId, Guid variantId, PublishPrice input, ICatalogPricing service, CancellationToken ct) =>
            service.Publish(tenantId, variantId, input, ct));
        pricing.MapGet("/history", (Guid tenantId, Guid variantId, string kind, string? supplier, long? beforeRevision,
            ICatalogPricing service, CancellationToken ct) =>
            service.History(tenantId, variantId, kind, supplier, beforeRevision, ct));
        pricing.MapGet("/compare", (Guid tenantId, Guid variantId, string kind, DateOnly on,
            ICatalogPricing service, CancellationToken ct) =>
            service.Compare(tenantId, variantId, kind, on, ct));
        catalog.MapPost("/pricing/imports", (Guid tenantId, ApplyList input, ICatalogPricing service, CancellationToken ct) =>
            service.Import(tenantId, input, ct)).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(65536));
    }
}
