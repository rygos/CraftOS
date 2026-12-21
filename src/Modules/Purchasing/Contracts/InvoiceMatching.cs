using System.Text.Json.Serialization;

namespace CraftOS.Purchasing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MatchAccount(int Position, Guid PackageId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConfirmMatch(Guid OrderId, long Revision, string? Digest, string? ReceiptKey,
    bool Confirmed, MatchAccount[]? Accounts);

public sealed record SupplierAddress(string Street, string PostalCode, string City, string Country);
public sealed record PurchaseBill(Guid IncomingId, string Digest, string OrderReference, string Seller,
    SupplierAddress Address, string Number,
    DateOnly IssuedOn, string Net, bool Final, BilledItem[] Items);
public sealed record BilledItem(string Id, string Name, string Quantity, string Unit, string Basis, string Price, string Net);
public sealed record ReceiptPart(Guid ReceiptId, string Slip, int SlipLine, string Quantity);
public sealed record CostOption(Guid PackageId, string Title, Guid OrderId, string OrderNumber);
public sealed record CostAccount(DemandProject Project, PlanMaterial? Plan, CostOption? Target = null,
    CostOption[]? Options = null, bool Recorded = false, bool Approved = false);
public sealed record LineComparison(BilledItem Bill, string? Problem, int? Position = null, string? Article = null,
    string? Unit = null, string? Ordered = null, string? Available = null, string? Invoiced = null,
    string? ExpectedNet = null, ReceiptPart[]? Deliveries = null, CostAccount? Account = null);
public sealed record InvoiceComparison(Guid IncomingId, string Digest, string Invoice, string Seller, string OrderNumber,
    string Net, Guid? OrderId, long? Revision, string? Problem, LineComparison[] Lines,
    DateTime? MatchedAt = null, Guid? MatchedBy = null, bool CanConfirm = false, string? ReceiptKey = null);

public interface IInvoiceMatching
{
    Task<Guid[]?> Matched(Guid tenant, Guid company, Guid[] ids, CancellationToken ct);
    Task<InvoiceComparison> Inspect(Guid tenant, Guid company, Guid incoming, CancellationToken ct);
    Task<InvoiceComparison> Confirm(Guid tenant, Guid company, Guid incoming, ConfirmMatch request, CancellationToken ct);
}

public interface IPurchaseMatches
{
    Task<Guid[]> Matched(Guid tenant, Guid company, Guid[] ids, CancellationToken ct);
    Task<bool> Accessible(Guid tenant, Guid company, CancellationToken ct);
    Task<InvoiceComparison> Compare(Guid tenant, Guid company, PurchaseBill bill, CancellationToken ct);
    Task<InvoiceComparison> Record(Guid tenant, Guid company, PurchaseBill bill, InvoiceComparison review, CancellationToken ct);
}
