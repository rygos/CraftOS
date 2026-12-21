using System.Text.Json.Serialization;

namespace CraftOS.Billing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PrepareElectronicCopy(string? Digest, string? Profile, [property: JsonRequired] bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReceiveInvoice(string? Format, byte[]? Original, [property: JsonRequired] bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TransferInvoice(string? Digest, string? OrderReference, [property: JsonRequired] bool Confirmed);

public sealed record ElectronicFormat(string Profile, string Digest, string XmlDigest, Guid GeneratedBy, DateTime GeneratedAt);
public sealed record ReceivedLine(string Id, string Name, string Quantity, string Unit, string Basis, string Price,
    string Net, string Category, string Rate);
public sealed record ReceivedParty(string Name, BillAddress Address, string Email, string? VatId, string? Code);
public sealed record PriorReference(string Number, DateOnly IssuedOn);
public sealed record ReceivedInvoice(string Number, string Type, DateOnly IssuedOn, DateOnly DueOn,
    DateOnly ServiceDate, bool Planned, string? Note, ReceivedParty Seller, string Contact, string Phone,
    ReceivedParty Buyer, string BuyerReference, string? OrderReference, string? SalesOrder, string Iban,
    string PaymentReference, PriorReference[] Previous, ReceivedLine[] Lines, TaxGroup[] Groups,
    string Net, string Tax, string Gross, string Prepaid, string Payable,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string? PaymentTerms = null);
public sealed record InvoiceInspection(string? Profile, string Status, string Reason, ReceivedInvoice? Invoice);
public sealed record IncomingSummary(Guid Id, string Format, string Status, string Reason,
    string? Seller, string? Number, string? Payable, DateTime ReceivedAt, bool Transferred);
public sealed record IncomingPage(IncomingSummary[] Items, Guid? Next);
public sealed record PurchaseReference(Guid Id, Guid IncomingId, string Digest, string OrderReference,
    string Seller, string Number, DateOnly IssuedOn, string Gross, string Payable, Guid TransferredBy, DateTime TransferredAt);
public sealed record PurchasePage(PurchaseReference[] Items, Guid? Next, Guid[]? Matched = null)
{
    public bool CanCompare => Matched != null;
}
public sealed record IncomingFile(Guid Id, string Format, int Size, string Digest, string? XmlDigest,
    string Rules, Guid ReceivedBy, DateTime ReceivedAt, InvoiceInspection Inspection, PurchaseReference? Transfer);

public interface IElectronicFiles
{
    Task<byte[]> Pack(byte[] pdf, byte[] xml, CancellationToken ct);
    Task<byte[]?> Inspect(string format, byte[] original, CancellationToken ct);
}

public partial interface IBilling
{
    Task<ElectronicFormat> ConvertInvoice(Guid tenant, Guid company, Guid invoice, PrepareElectronicCopy request, CancellationToken ct);
    Task<InvoiceCopy> Hybrid(Guid tenant, Guid company, Guid invoice, CancellationToken ct);
    Task<IncomingFile> Receive(Guid tenant, Guid company, ReceiveInvoice request, CancellationToken ct);
    Task<IncomingPage> Inbox(Guid tenant, Guid company, Guid? after, CancellationToken ct);
    Task<IncomingFile> Incoming(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<InvoiceCopy> IncomingOriginal(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<PurchaseReference> Transfer(Guid tenant, Guid company, Guid id, TransferInvoice request, CancellationToken ct);
    Task<PurchasePage> Purchases(Guid tenant, Guid company, Guid? after, CancellationToken ct);
}
