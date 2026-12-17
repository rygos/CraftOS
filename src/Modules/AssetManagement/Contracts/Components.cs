using System.Text.Json.Serialization;

namespace CraftOS.AssetManagement.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewEquipment(Guid CustomerId, Guid PropertyId, string? Number, string? Name);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewPosition(Guid VariantId, string? Number, string? Name);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ComponentScan(long Revision, string? Kind, string? Code);

public sealed record EquipmentRow(Guid Id, Guid CustomerId, Guid PropertyId, string Number, string Name);
public sealed record PositionRow(Guid Id, Guid EquipmentId, string Number, string Name, Guid VariantId,
    Guid? InstalledLabelId, Guid? InstalledVariantId, string? Batch, string? Serial, long Revision);
public sealed record ComponentPage<T>(T[] Items, Guid? Next);
public sealed record ComponentSelection(Guid ExpectedVariant, long Revision, Guid LabelId,
    Guid VariantId, string? Batch, string? Serial);

public interface IAssetComponents
{
    Task<ComponentPage<EquipmentRow>> List(Guid tenantId, Guid? propertyId, Guid? after, CancellationToken ct);
    Task<EquipmentRow> Read(Guid tenantId, Guid equipmentId, CancellationToken ct);
    Task<EquipmentRow> Register(Guid tenantId, NewEquipment input, CancellationToken ct);
    Task<ComponentPage<PositionRow>> Positions(Guid tenantId, Guid equipmentId, Guid? after, CancellationToken ct);
    Task<PositionRow> GetForEdit(Guid tenantId, Guid equipmentId, Guid positionId, CancellationToken ct);
    Task<PositionRow> Add(Guid tenantId, Guid equipmentId, NewPosition input, CancellationToken ct);
    Task<PositionRow> Install(Guid tenantId, Guid equipmentId, Guid positionId, ComponentSelection input, CancellationToken ct);
}
