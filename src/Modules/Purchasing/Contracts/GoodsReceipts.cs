using System.Text.Json.Serialization;

namespace CraftOS.Purchasing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetDeliveryDate(long Revision, DateOnly ExpectedOn, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReceiveGoods(Guid RequestId, Guid PlaceId, string? Slip, int SlipLine, DateOnly ArrivedOn,
    string? Quantity, string? Note);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InspectGoods(long Revision, string? Decision, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AcceptStock(long Revision, string? Serial, string? Batch);

public sealed record DeliveryRights(bool Receive, bool Inspect, bool Post, bool Claims);
public sealed record DeliveryDate(long Revision, DateOnly ExpectedOn, string Reason, Guid Actor, DateTime RecordedAt);
public sealed record DeliveryDue(Guid OrderId, Guid DemandId, int Position, string Number, string Supplier, string Article,
    string? Variant, string Destination, bool Site, string Unit, string Ordered, string Remaining,
    DateOnly NeededBy, DateOnly ExpectedOn, bool Late);
public sealed record DeliveryPage(DateOnly Today, DeliveryDue[] Items, DateOnly? NextDate, Guid? Next);
public sealed record DeliveryPlace(Guid PlaceId, Guid? AccountId, string Warehouse, string Name, string Kind,
    string Location, string Bin, string BinName, bool Writable, bool Serial, bool Batch);
public sealed record GoodsVerdict(long Revision, string Status, string Reason, Guid Actor, DateTime RecordedAt);
public sealed record GoodsPosting(long Sequence, string? Serial, string? Batch, Guid Actor, DateTime RecordedAt);
public sealed record ReceivedLot(Guid Id, Guid PlaceId, string Slip, int SlipLine, DateOnly ArrivedOn,
    string Quantity, string? Note, string Status, GoodsVerdict[] Checks, GoodsPosting? Posting,
    Guid Actor, DateTime RecordedAt);
public sealed record DeliveryFile(Guid OrderId, string Number, DateOnly OrderDate, DateOnly Today, int Position,
    DemandLine Demand, DeliveryRights Rights, DeliveryDate[] Promises, DateOnly ExpectedOn, string Remaining,
    string Received, string Checking, string Blocked, string Accepted, string Rejected, DeliveryPlace[] Places,
    ReceivedLot[] Receipts, bool Restricted);

public interface IGoodsReceipts
{
    Task<DeliveryPage> Due(Guid tenant, Guid company, bool late, bool complete, DateOnly? date, Guid? after, CancellationToken ct);
    Task<DeliveryFile> Delivery(Guid tenant, Guid company, Guid orderId, Guid demandId, CancellationToken ct);
    Task<DeliveryFile> Promise(Guid tenant, Guid company, Guid orderId, Guid demandId, SetDeliveryDate input, CancellationToken ct);
    Task<DeliveryFile> Receive(Guid tenant, Guid company, Guid orderId, Guid demandId, ReceiveGoods input, CancellationToken ct);
    Task<DeliveryFile> Inspect(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId, InspectGoods input, CancellationToken ct);
    Task<DeliveryFile> Book(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId, AcceptStock input, CancellationToken ct);
}
