using System.Text.Json.Serialization;

namespace CraftOS.Inventory.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AddPlace(string? Location, string? LocationName, string? Code, string? Name);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegisterWarehouse(string? Code, string? Name, string? Kind, Guid BranchId,
    string? Assignment, AddPlace? FirstPlace);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AssignWarehouse(Guid MembershipId, long Revision, string? Access, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetStoragePermit(long Revision, bool? Allowed, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DescribeHazard(long Revision, string? Number, string? Name, string? Reference,
    string? Information, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DecideSafety(long Revision, bool? Approve, string? Reason);

public sealed record WarehouseBranch(Guid Id, string Code, string Name);
public sealed record WarehouseMember(Guid MembershipId, Guid UserId, string Name);
public sealed record Consignor(Guid Id, string Number, string Name, bool Active);
public sealed record StorageRights(bool Manage, bool Mark, bool Approve, bool Permit, bool Consign, bool Suppliers,
    bool Counts);
public sealed record WarehouseRow(Guid Id, string Code, string Name, string Kind, WarehouseBranch Branch,
    string? Assignment, bool Writable, int Locations, int Places, int Accounts);
public sealed record WarehouseIndex(StorageRights Rights, WarehouseBranch[] Branches, WarehouseRow[] Warehouses,
    string[] Unassigned, bool Structured);
public sealed record WarehousePermission(WarehouseMember Member, long Revision, string Access, string? Reason,
    Guid? Actor, DateTime? RecordedAt);
public sealed record StoragePermit(long Revision, bool Allowed, string Reason, Guid Actor, DateTime RecordedAt);
public sealed record StoragePlace(Guid Id, string Location, string LocationName, string Code, string Name,
    bool Initial, StoragePermit? Permit);
public sealed record HazardInfo(long Revision, string Number, string Name, string? Reference, string? Information,
    bool Approved, string Reason, Guid Actor, DateTime RecordedAt);
public sealed record VendorQuantity(Guid? SupplierId, string? Number, string? Name, string Quantity);
public sealed record PlaceQuantity(Guid PlaceId, string Own, VendorQuantity[] Consignments);
public sealed record RefillSource(Guid AccountId, string Warehouse, string Name, long Sequence, long Revision,
    string Supply, string Quantity);
public sealed record RefillAdvice(string Missing, string Status, RefillSource? Source);
public sealed record StoredArticle(StockBalance Stock, HazardInfo? Hazard, PlaceQuantity[] Quantities,
    RefillAdvice? Refill = null);
public sealed record WarehouseView(WarehouseRow Warehouse, StoragePlace[] Places, StoredArticle[] Items, Guid? Next);
public sealed record WarehouseAddress(Guid PlaceId, string Location, string Code, string? SupplierNumber,
    string? SupplierName, long? SafetyRevision, long? PermitRevision);

public interface IWarehouseSources
{
    Task<WarehouseBranch[]> Branches(Guid tenant, Guid company, CancellationToken ct);
    Task<WarehouseMember[]> Members(Guid tenant, Guid company, CancellationToken ct);
    Task<StockAssignment> Order(Guid tenant, Guid company, MovementOrder order, CancellationToken ct);
    Task<Consignor> Supplier(Guid tenant, Guid supplier, CancellationToken ct);
}

public interface IWarehouses
{
    Task<WarehouseIndex> Directory(Guid tenant, Guid company, CancellationToken ct);
    Task<WarehouseRow> Register(Guid tenant, Guid company, RegisterWarehouse input, CancellationToken ct);
    Task<WarehouseView> View(Guid tenant, Guid company, Guid warehouse, Guid? after, CancellationToken ct);
    Task<StoragePlace> Add(Guid tenant, Guid company, Guid warehouse, AddPlace input, CancellationToken ct);
    Task<WarehousePermission[]> Members(Guid tenant, Guid company, Guid warehouse, CancellationToken ct);
    Task<WarehousePermission> Assign(Guid tenant, Guid company, Guid warehouse, AssignWarehouse input, CancellationToken ct);
    Task<StoragePermit[]> Permits(Guid tenant, Guid company, Guid warehouse, Guid place, CancellationToken ct);
    Task<StoragePermit> Permit(Guid tenant, Guid company, Guid warehouse, Guid place, SetStoragePermit input, CancellationToken ct);
    Task<HazardInfo[]> Hazards(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<HazardInfo> Describe(Guid tenant, Guid company, Guid id, DescribeHazard input, CancellationToken ct);
    Task<HazardInfo> Decide(Guid tenant, Guid company, Guid id, DecideSafety input, CancellationToken ct);
}
