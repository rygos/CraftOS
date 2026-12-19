using System.Text.Json.Serialization;

namespace CraftOS.Purchasing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetPurchaseLimit(long Revision, string? Amount, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PurchaseProject(Guid CustomerId, Guid ProjectId, Guid? PlanId, long? ProjectRevision);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AddDemand(Guid RequestId, Guid SupplierId, string? SupplierItem, string? UnitNet,
    DateOnly NeededBy, string? Unit, string? Quantity, string? Warehouse, PurchaseProject? Project,
    Guid? VariantId = null, bool ReleasePlan = false);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StartPurchase(Guid RequestId, Guid[]? DemandIds, DateOnly OrderDate, string? Note);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RevisePurchase(long Sequence, DateOnly OrderDate, string? Note, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApprovePurchase(long Sequence, long Revision, string? Net, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SendPurchase(long Sequence, long Revision, Guid SupplierId, bool Confirmed,
    bool TestLostReceipt = false);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VerifyReceipt(long Sequence, long Revision, string? Reference);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PurchaseReply(long Sequence, long Revision, Guid SupplierId, string? Reference,
    string? Decision, string? Message);

public sealed record PurchaseRights(bool Edit, bool Plans, bool Projects, bool ManageLimit, bool Approve,
    bool Unlimited, bool Send, bool TestSupplier, bool TestEnabled, bool Receipts = false, bool ProjectReceipts = false,
    bool Inquiries = false);
public sealed record PurchaseAccess(DateOnly Today, BuyerCompany[] Companies, PurchaseRights Rights);
public sealed record PurchaseLimit(long Revision, string Amount, string Reason, Guid Actor, DateTime RecordedAt);
public sealed record DemandProject(Guid CustomerId, Guid ProjectId, string Number, string Name);
public sealed record PlanMaterial(Guid Id, string Name, string Quantity, string Unit, string Source, bool Allocated = false);
public sealed record MaterialPlan(DemandProject Project, long Revision, PlanMaterial[] Items);
public sealed record AvailableProjects(DemandProject[] Items, Guid? Next);
public sealed record DemandItem(Guid ProductId, string Number, string Name, string SupplierItem, SupplyVariant? Variant);
public sealed record DemandLine(Guid Id, Guid RequestId, Guid SupplierId, string SupplierNumber, string Supplier,
    DemandItem Article, string Quantity, string Unit, string UnitNet, DateOnly NeededBy, string? Warehouse,
    DemandProject? Project, PlanMaterial? Plan, long? PlanRevision, Guid Actor, DateTime RecordedAt, StockOrigin? StockSource = null,
    ShopOrigin? ShopSource = null);
public sealed record DemandReceipt(DemandLine Demand, Guid? OrderId);
public sealed record PurchasePage<T>(T[] Items, Guid? Next);
public sealed record PurchaseListEntry(Guid Id, string Number, string Supplier, string Kind, int Lines,
    long Revision, string Status, string Net, DateOnly OrderDate);
public sealed record PurchaseBoard(PurchaseAccess Access, PurchaseLimit? Limit, PurchasePage<DemandLine> Open,
    PurchasePage<PurchaseListEntry> Orders);
public sealed record PurchaseDiscount(string Reference, long Revision, string Discount, string Terms);
public sealed record PurchaseParty(Guid Id, string Number, string Name, long Revision);
public sealed record PurchaseLine(int Position, DemandLine Demand, string Net);
public sealed record PurchaseVersion(long Revision, DateOnly OrderDate, string Kind, string? Note,
    PurchaseParty Supplier, PurchaseDiscount? Agreement, PurchaseLine[] Lines, string Net, string Currency);
public sealed record TradeReceipt(string Profile, string Binding, string State, string? Response, string? Order);
public sealed record OrderFormat(TradeReceipt Stamp, Func<PurchaseVersion, string, DateTime, string> Write);
public sealed record PurchaseEvent(long Sequence, long Revision, string Status, Guid Actor, DateTime RecordedAt,
    string? Reason, string? Limit, string? Reference, TradeReceipt? Edi = null);
public sealed record PurchaseTransmission(string Reference, long Revision, string Recipient, string Digest,
    string Payload, DateTime SentAt);
public sealed record PurchaseFile(Guid Id, string Number, Guid CompanyId, PurchaseVersion[] Versions,
    PurchaseEvent[] Events, PurchaseTransmission? Transmission, PurchaseLimit? Limit, PurchaseRights Rights);

public interface IOrderExchange
{
    Task<PurchaseFile> InspectReply(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<PurchaseFile> Dispatch(Guid tenant, Guid company, Guid id, SendPurchase input, OrderFormat? format,
        CancellationToken ct);
    Task<PurchaseFile> RecordReply(Guid tenant, Guid company, Guid id, PurchaseReply input, TradeReceipt? receipt,
        CancellationToken ct);
}

public interface IPurchaseOrders
{
    Task<PurchaseAccess> Access(Guid tenant, CancellationToken ct);
    Task<PurchaseBoard> Board(Guid tenant, Guid company, CancellationToken ct);
    Task<PurchasePage<DemandLine>> Open(Guid tenant, Guid company, Guid? after, CancellationToken ct);
    Task<PurchasePage<PurchaseListEntry>> List(Guid tenant, Guid company, Guid? after, CancellationToken ct);
    Task<PurchaseLimit> SetLimit(Guid tenant, Guid company, SetPurchaseLimit input, CancellationToken ct);
    Task<AvailableProjects> Projects(Guid tenant, Guid company, string? term, Guid? after, CancellationToken ct);
    Task<MaterialPlan> Plan(Guid tenant, Guid company, Guid customerId, Guid projectId, CancellationToken ct);
    Task<DemandReceipt> Add(Guid tenant, Guid company, AddDemand input, CancellationToken ct);
    Task<PurchaseFile> Start(Guid tenant, Guid company, StartPurchase input, CancellationToken ct);
    Task<PurchaseFile> Read(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<PurchaseFile> Revise(Guid tenant, Guid company, Guid id, RevisePurchase input, CancellationToken ct);
    Task<PurchaseFile> Approve(Guid tenant, Guid company, Guid id, ApprovePurchase input, CancellationToken ct);
    Task<PurchaseFile> Send(Guid tenant, Guid company, Guid id, SendPurchase input, CancellationToken ct);
    Task<PurchaseFile> Verify(Guid tenant, Guid company, Guid id, VerifyReceipt input, CancellationToken ct);
    Task<PurchaseFile> Reply(Guid tenant, Guid company, Guid id, PurchaseReply input, CancellationToken ct);
}
