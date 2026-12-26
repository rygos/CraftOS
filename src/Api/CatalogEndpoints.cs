using CraftOS.AssetManagement.Contracts.V1;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Documents.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public interface ICatalogAssignments
{
    Task<ArticleMedia> Attach(Guid tenantId, Guid variantId, NewArticleFile input, CancellationToken ct);
    Task<PositionRow> Add(Guid tenantId, Guid equipmentId, NewPosition input, CancellationToken ct);
    Task<PositionRow> Assign(Guid tenantId, Guid equipmentId, Guid positionId, ComponentScan input, CancellationToken ct);
}

public static class CatalogEndpoints
{
    public static void MapCatalog(this IEndpointRouteBuilder endpoints)
    {
        var tenant = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}").WithMetadata(new AccountAccess());
        var catalog = tenant.MapGroup("/catalog").WithTags("Catalog");
        var numbers = catalog.MapGroup("/number-series");
        numbers.MapGet("", (Guid tenantId, IProductCatalog service, CancellationToken ct) =>
            service.NumberSeries(tenantId, ct));
        numbers.MapPost("/{kind}/preview", (Guid tenantId, string kind, SetDirectorySeries input,
            IProductCatalog service, CancellationToken ct) => service.PreviewSeries(tenantId, kind, input, ct));
        numbers.MapPut("/{kind}", (Guid tenantId, string kind, SetDirectorySeries input,
            IProductCatalog service, CancellationToken ct) => service.ConfigureSeries(tenantId, kind, input, ct));
        catalog.MapGet("/manufacturers", (Guid tenantId, Guid? after, IProductCatalog service, CancellationToken ct) =>
            service.Directory(tenantId, true, after, ct));
        catalog.MapPost("/manufacturers", (Guid tenantId, RegisterEntry input, IProductCatalog service, CancellationToken ct) =>
            service.Register(tenantId, true, input, ct));
        catalog.MapGet("/groups", (Guid tenantId, Guid? after, IProductCatalog service, CancellationToken ct) =>
            service.Directory(tenantId, false, after, ct));
        catalog.MapPost("/groups", (Guid tenantId, RegisterEntry input, IProductCatalog service, CancellationToken ct) =>
            service.Register(tenantId, false, input, ct));
        catalog.MapGet("/groups/{groupId:guid}/features", (Guid tenantId, Guid groupId, IProductCatalog service,
            CancellationToken ct) => service.Features(tenantId, groupId, ct));
        catalog.MapPost("/groups/{groupId:guid}/features", (Guid tenantId, Guid groupId, NewFeature input,
            IProductCatalog service, CancellationToken ct) => service.Define(tenantId, groupId, input, ct));

        var products = catalog.MapGroup("/products");
        products.MapPost("/search", (Guid tenantId, SearchProducts input, IProductCatalog service, CancellationToken ct) =>
            service.Search(tenantId, input, ct));
        products.MapPost("/find", (Guid tenantId, LookupNumber input, IProductCatalog service, CancellationToken ct) =>
            service.Find(tenantId, input, ct));
        products.MapGet("/{id:guid}", (Guid tenantId, Guid id, IProductCatalog service, CancellationToken ct) =>
            service.Read(tenantId, id, ct));
        products.MapPost("", (Guid tenantId, NewProduct input, IProductCatalog service, CancellationToken ct) =>
            service.Add(tenantId, input, ct));
        products.MapPut("/{id:guid}", (Guid tenantId, Guid id, ChangeProduct input, IProductCatalog service, CancellationToken ct) =>
            service.Change(tenantId, id, input, ct));
        products.MapPost("/{id:guid}/variants", (Guid tenantId, Guid id, NewVariant input, IProductCatalog service, CancellationToken ct) =>
            service.AddVariant(tenantId, id, input, ct));
        products.MapPost("/{id:guid}/variants/{variantId:guid}/retire", (Guid tenantId, Guid id, Guid variantId,
            RetireVariant input, IProductCatalog service, CancellationToken ct) =>
            service.Retire(tenantId, id, variantId, input.Revision, ct));
        products.MapPost("/{id:guid}/variants/{variantId:guid}/links", (Guid tenantId, Guid id, Guid variantId,
            ApproveLink input, IProductCatalog service, CancellationToken ct) => service.Approve(tenantId, id, variantId, input, ct));

        var variant = catalog.MapGroup("/variants/{variantId:guid}");
        variant.MapGet("", (Guid tenantId, Guid variantId, IProductCatalog service, CancellationToken ct) =>
            service.Resolve(tenantId, variantId, false, ct));
        variant.MapGet("/replacement", (Guid tenantId, Guid variantId, IProductCatalog service, CancellationToken ct) =>
            service.Resolve(tenantId, variantId, true, ct));
        variant.MapGet("/labels", (Guid tenantId, Guid variantId, Guid? after, IProductCatalog service, CancellationToken ct) =>
            service.Labels(tenantId, variantId, after, ct));
        variant.MapPost("/labels", (Guid tenantId, Guid variantId, NewLabel input, IProductCatalog service, CancellationToken ct) =>
            service.Mark(tenantId, variantId, input, ct));
        catalog.MapPost("/identify", (Guid tenantId, Scan input, IProductCatalog service, CancellationToken ct) =>
            service.Identify(tenantId, input, null, ct));

        var files = variant.MapGroup("/files").WithTags("Documents");
        files.MapGet("", (Guid tenantId, Guid variantId, Guid? after, IVariantMedia media, CancellationToken ct) =>
            media.List(tenantId, variantId, after, ct));
        files.MapPost("", (Guid tenantId, Guid variantId, NewArticleFile input, ICatalogAssignments service, CancellationToken ct) =>
            service.Attach(tenantId, variantId, input, ct)).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(750000));
        files.MapGet("/{id:guid}", async (Guid tenantId, Guid variantId, Guid id, IVariantMedia media,
            HttpResponse response, CancellationToken ct) =>
        {
            var download = await media.Read(tenantId, variantId, id, ct);
            response.Headers.CacheControl = "private, no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            return TypedResults.File(download.Content, download.ContentType, download.Name);
        });
        files.MapDelete("/{id:guid}", async (Guid tenantId, Guid variantId, Guid id, IVariantMedia media, CancellationToken ct) =>
        {
            await media.Withdraw(tenantId, variantId, id, ct);
            return TypedResults.NoContent();
        });

        var equipment = tenant.MapGroup("/assets/equipment").WithTags("AssetManagement");
        equipment.MapGet("", (Guid tenantId, Guid? propertyId, Guid? after, IAssetComponents assets, CancellationToken ct) =>
            assets.List(tenantId, propertyId, after, ct));
        equipment.MapPost("", (Guid tenantId, NewEquipment input, IAssetComponents assets, CancellationToken ct) =>
            assets.Register(tenantId, input, ct));
        var positions = equipment.MapGroup("/{equipmentId:guid}/positions");
        positions.MapGet("", (Guid tenantId, Guid equipmentId, Guid? after, IAssetComponents assets, CancellationToken ct) =>
            assets.Positions(tenantId, equipmentId, after, ct));
        positions.MapPost("", (Guid tenantId, Guid equipmentId, NewPosition input, ICatalogAssignments service, CancellationToken ct) =>
            service.Add(tenantId, equipmentId, input, ct));
        positions.MapPost("/{positionId:guid}/assign", (Guid tenantId, Guid equipmentId, Guid positionId, ComponentScan input,
            ICatalogAssignments service, CancellationToken ct) => service.Assign(tenantId, equipmentId, positionId, input, ct));
    }
}
