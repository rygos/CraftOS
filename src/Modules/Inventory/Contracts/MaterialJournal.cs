using System.Text.Json.Serialization;

namespace CraftOS.Inventory.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MovementOrder(Guid CustomerId, Guid OrderId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RefillRevisions(long Source, long Target);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MovementTarget(Guid AccountId, Guid PlaceId, long Sequence,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RefillRevisions? Refill = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetTracking(long Revision, bool Serial, bool Batch, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetEntryPrice(long Revision, string? UnitCost, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReserveQuantity(Guid RequestId, Guid PlaceId, MovementOrder? Order, string? Quantity,
    string? Reason, string? Serial = null, string? Batch = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReleaseQuantity(Guid RequestId, long Revision, MovementOrder? Order, string? Quantity, string? Reason);

public sealed record StockAssignment(Guid CustomerId, Guid OrderId, string Number);
public sealed record TrackingInfo(long Revision, bool Serial, bool Batch, string Reason, Guid Actor, DateTime RecordedAt);
public sealed record TraceRights(bool Orders, bool Correct, bool Value, bool EditPrice, bool Reserve);
public sealed record Destination(Guid AccountId, string Warehouse, string Name, long Sequence, StoragePlace[] Places);
public sealed record JournalSite(Guid AccountId, string Warehouse, long Sequence);
public sealed record LabelStock(Guid PlaceId, string? Serial, string? Batch, Guid? SupplierId, string Quantity, string Free);
public sealed record MovementOrigin(string Warehouse, long Sequence, string Quantity);
public sealed record JournalLine(Guid AccountId, string Warehouse, string Unit, Movement Entry,
    JournalSite? Related, StockAssignment? Order, string? Returnable, bool Reversible, MovementOrigin[] Origins);
public sealed record JournalPage(TrackingInfo? Tracking, bool CanChangeTracking, TraceRights Rights,
    Destination[] Destinations, LabelStock[] Labels, JournalLine[] Items, Guid? Next);
public sealed record PriceVersion(long Revision, string UnitCost, string Reason, Guid Actor, DateTime RecordedAt);
public sealed record PricedLayer(Guid? AccountId, string? Warehouse, long? Sequence, string Quantity, string? UnitCost);
public sealed record StockValuation(DateOnly Day, string Unit, string Quantity, string Missing, string PricedValue,
    string? Total, PricedLayer[] Layers);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PickQuantity(Guid RequestId, long Revision, Guid PlaceId, MovementOrder? Order, string? Quantity,
    string? Reason, long? Sequence = null);

public sealed record HeldStock(Guid Id, long Revision, Guid PlaceId, StockAssignment Order, string Quantity,
    string? Serial, string? Batch, string Initial, string Picked, string Issued, string Released, string Reason,
    DateTime CreatedAt);

public sealed record ReservationStep(long Revision, string Action, string Quantity, string Reason, Guid Actor,
    DateTime RecordedAt, long? Movement);

public sealed record ReservationHistory(HeldStock Reservation, ReservationStep[] Steps, long? Earlier);

public sealed record ReservationPage(HeldStock[] Items, Guid? Next);

public interface IMaterialJournal
{
    Task<TrackingInfo> Track(Guid tenant, Guid company, Guid id, SetTracking input, CancellationToken ct);
    Task<JournalPage> Journal(Guid tenant, Guid company, Guid id, string? serial, string? batch,
        string? order, Guid? before, CancellationToken ct);
    Task<PriceVersion[]> Prices(Guid tenant, Guid company, Guid id, long sequence, CancellationToken ct);
    Task<PriceVersion> Price(Guid tenant, Guid company, Guid id, long sequence, SetEntryPrice input, CancellationToken ct);
    Task<StockValuation> Valuation(Guid tenant, Guid company, Guid id, DateOnly? day, CancellationToken ct);
    Task<ReservationPage> Reservations(Guid tenant, Guid company, Guid id, string? order, bool closed, Guid? after,
        CancellationToken ct);
    Task<ReservationHistory> Reservation(Guid tenant, Guid company, Guid id, Guid reservation, long? before,
        CancellationToken ct);
    Task<HeldStock> Pick(Guid tenant, Guid company, Guid id, Guid reservation, string action, PickQuantity input,
        CancellationToken ct);
    Task<HeldStock> Reserve(Guid tenant, Guid company, Guid id, ReserveQuantity input, CancellationToken ct);
    Task<HeldStock> Release(Guid tenant, Guid company, Guid id, Guid reservation, ReleaseQuantity input, CancellationToken ct);
}
