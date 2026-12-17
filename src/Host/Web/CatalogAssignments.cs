using CraftOS.Api;
using CraftOS.AssetManagement.Contracts.V1;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;

namespace CraftOS.Host;

internal sealed class CatalogAssignments(IProductCatalog catalog, IVariantMedia media, IAssetComponents assets)
    : ICatalogAssignments
{
    public async Task<ArticleMedia> Attach(Guid tenantId, Guid variantId, NewArticleFile input, CancellationToken ct)
    {
        var variant = await catalog.Resolve(tenantId, variantId, false, ct);
        if (variant.Retired) throw ModuleException.Conflict();
        return await media.Add(tenantId, variant.Id, input, ct);
    }

    public async Task<PositionRow> Add(Guid tenantId, Guid equipmentId, NewPosition input, CancellationToken ct)
    {
        var variant = await catalog.Resolve(tenantId, input.VariantId, false, ct);
        if (variant.Retired) throw ModuleException.Conflict();
        return await assets.Add(tenantId, equipmentId, input, ct);
    }

    public async Task<PositionRow> Assign(Guid tenantId, Guid equipmentId, Guid positionId, ComponentScan input, CancellationToken ct)
    {
        var position = await assets.GetForEdit(tenantId, equipmentId, positionId, ct);
        if (position.Revision != input.Revision) throw ModuleException.Conflict();
        var identified = await catalog.Identify(tenantId, new Scan(input.Kind, input.Code), position.VariantId, ct);
        var label = identified.Label;
        var selection = new ComponentSelection(position.VariantId, position.Revision, label.Id,
            identified.Variant.Id, label.Batch, label.Serial);
        return await assets.Install(tenantId, equipmentId, positionId, selection, ct);
    }
}
