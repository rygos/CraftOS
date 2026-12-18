using System.Text.Json.Serialization;

namespace CraftOS.Inventory.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetLevels(long Revision, string? Minimum, string? Reorder, string? Target, bool Enabled, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StartStock(Guid RequestId, string? Warehouse, Guid ProductId, Guid VariantId,
    string? Unit, SetLevels? Levels);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PostStockEntry(Guid RequestId, long Sequence, string? Kind, string? Quantity, string? Reason,
    Guid? PlaceId = null, Guid? SupplierId = null, string? Serial = null, string? Batch = null,
    string? Unit = null, MovementOrder? Order = null, MovementTarget? Target = null, long? Against = null);

public sealed record StockCompany(Guid Id, string Name);
public sealed record StockAccess(StockCompany[] Companies, bool Levels, bool Post, bool Prepare);
public sealed record StockArticle(Guid ProductId, Guid VariantId, string Number, string Name, string Variant);
public sealed record StockLimits(long Revision, string Minimum, string Reorder, string Target, bool Enabled,
    string Reason, Guid Actor, DateTime RecordedAt);
public sealed record StockBalance(Guid Id, string Warehouse, StockArticle Article, string Unit,
    StockLimits Limits, long Sequence, string OnHand, string Reserved, string Available);
public sealed record StockPage(StockBalance[] Items, Guid? Next);
public sealed record Movement(long Sequence, string Kind, string Quantity, string Reason, Guid Actor, DateTime RecordedAt,
    WarehouseAddress? Address = null, string? Action = null, string? Serial = null, string? Batch = null);
public sealed record StockHistory(StockBalance Balance, Movement[] Movements, long? Earlier, StockLimits[] Policies,
    Guid? WarehouseId = null, bool Writable = true);
public sealed record StockThresholds(string Available, string Minimum, string Reorder, string Target, bool Enabled);
public sealed record StockAdvice(string Projected, string Suggested, string Status, bool BelowMinimum);

public interface IStockBook
{
    Task<StockAccess> Access(Guid tenant, CancellationToken ct);
    Task<StockPage> List(Guid tenant, Guid company, string? warehouse, Guid? after, CancellationToken ct);
    Task<StockBalance> Balance(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<StockHistory> History(Guid tenant, Guid company, Guid id, long? before, CancellationToken ct);
    Task<StockBalance> Open(Guid tenant, Guid company, StartStock input, CancellationToken ct);
    Task<StockBalance> Change(Guid tenant, Guid company, Guid id, SetLevels input, CancellationToken ct);
    Task<StockBalance> Post(Guid tenant, Guid company, Guid id, PostStockEntry input, CancellationToken ct);
    StockAdvice Advise(StockThresholds balance, decimal incoming, decimal pending, bool otherUnits);
}
