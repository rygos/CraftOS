using System.Text.Json.Serialization;

namespace CraftOS.Billing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetInvoiceRule([property: JsonRequired] long Revision, DateOnly Effective, string? Version,
    string? Street, string? PostalCode, string? City, string? VatId, string? Contact, string? Phone, string? Email,
    string? Iban, [property: JsonRequired] int TaxBasisPoints, int PaymentDays, [property: JsonRequired] bool ApprovalRequired,
    [property: JsonRequired] bool AutoDispatch, string? Evidence, [property: JsonRequired] bool Confirmed,
    TaxWindow? Policy = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetInvoiceRecipient([property: JsonRequired] long Revision, Guid RecipientId, long CustomerRevision,
    long RecipientRevision, Guid AddressId, string? Kind, string? Email, string? BuyerReference,
    string? VendorNumber, string? Evidence, [property: JsonRequired] bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InvoiceDraft(Guid CustomerId, Guid OrderId, Guid ContractId, long RecipientRevision,
    long RuleRevision, DateOnly ServiceDate, string? Subject, string? Note, int Months, DateOnly? Until,
    [property: JsonRequired] bool PropertyService, string? OrderReference = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ProgressDraft? Progress = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] TaxDraft? Tax = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] PaymentPlan? Plan = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewInvoice(Guid RequestId, InvoiceDraft Draft);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InvoiceAction(long Revision, string? Digest, string? Action, string? Reason,
    [property: JsonRequired] bool Confirmed, InvoiceDraft? Draft = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InvoiceTrigger(long Revision, string? Digest, [property: JsonRequired] bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DispatchInvoice(string? Digest, [property: JsonRequired] bool Confirmed);

public sealed record InvoiceCompany(Guid Id, string Name);
public sealed record InvoiceRights(bool Configure, bool Verify, bool Edit, bool Approve, bool Issue, bool Plans,
    bool Process, bool Dispatch, bool RecordPayments, bool PublishTaxRules, bool AssessTax,
    bool CreateFormat, bool ReadIncoming, bool ReceiveIncoming, bool DownloadIncoming, bool TransferIncoming, bool ReadPurchases,
    bool Correct, bool ManagePayments, bool ConnectPayments, bool ManageReminders, bool SendReminders,
    bool SimulatePayments);
public sealed record BillingIndex(InvoiceCompany[] Companies, InvoiceRights Rights, DateOnly Today, string TimeZone);
public sealed record BillAddress(string Street, string PostalCode, string City, string Country);
public sealed record InvoiceSeller(string Name, BillAddress Address, string VatId, string Contact, string Phone,
    string Email, string Iban);
public sealed record InvoiceRule(long Revision, DateOnly Effective, string Version, InvoiceSeller Seller,
    int TaxBasisPoints, int PaymentDays, bool ApprovalRequired, bool AutoDispatch, string Evidence, Guid VerifiedBy,
    DateTime VerifiedAt, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] TaxWindow? Policy = null);
// Only the first-draft editor. No seller profile, verification evidence or invoice history.
public sealed record DraftRuleKey(Guid QuoteId, long QuoteRevision, Guid ContractId, int Edition,
    Guid RecipientId, long RouteRevision);
public sealed record DraftTaxWindow(DateOnly Through, string Regime, bool RequireOrderReference);
public sealed record DraftRule(long Revision, DateOnly Effective, string Version, int TaxBasisPoints,
    int PaymentDays, bool ApprovalRequired, bool AutoDispatch, DraftTaxWindow? Policy);
public sealed record BillParty(Guid CustomerId, long CustomerRevision, Guid RecipientId, long RecipientRevision,
    string Number, string Name, string Kind, Guid AddressId, BillAddress Address);
public sealed record InvoiceRoute(long Revision, BillParty Party, string Kind, string Email, string BuyerReference,
    string? VendorNumber, string Channel, string Evidence, Guid VerifiedBy, DateTime VerifiedAt);
public sealed record RecipientCheck(BillParty Party, InvoiceRoute? Route, bool Current);
public sealed record InvoiceLine(string Name, string Quantity, string Unit, string UnitCode, string Net);
public sealed record BillableOrder(Guid CustomerId, Guid OrderId, Guid CompanyId, string Number, string Title,
    Guid ContractId, int Edition, DateOnly AgreedDate, InvoiceLine[] Lines, string Net);
public sealed record InvoiceInput(BillableOrder Order, RecipientCheck Recipient, Guid? FileId = null);
public sealed record InvoiceTotals(string Net, string Tax, string Gross, string Payable, string Rate);
public sealed record InvoiceTerms(BillableOrder Order, InvoiceRoute Route, InvoiceRule Rule, DateOnly ServiceDate,
    string Subject, string? Note, int Months, DateOnly? Until, bool PropertyService, InvoiceTotals Totals, string? OrderReference = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] InvoiceSettlement? Settlement = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] TaxAssessment? Tax = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] InvoiceCorrection? Correction = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] PaymentPlan? Plan = null);
public sealed record InvoiceReview(long Revision, string Digest, Guid ActorId, DateTime OccurredAt, string Reason);
public sealed record InvoiceRecord(Guid Id, string Number, long Sequence, Guid FileId, long Revision,
    DateOnly IssuedOn, DateOnly DueOn, InvoiceTerms Terms, InvoiceReview? Approval, Guid IssuedBy, DateTime IssuedAt);
public sealed record InvoiceCopy(byte[] Content, string Format, string Number, string Digest);
public sealed record InvoiceAudit(long Revision, string Action, string Status, string Digest, string? Reason,
    Guid ActorId, DateTime OccurredAt, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] TaxAudit? Tax = null);
public sealed record InvoiceAttempt(int Attempt, string Status, Guid ActorId, DateTime OccurredAt);
public sealed record SentInvoice(Guid ReceiptId, string Channel, string Destination, string Digest, DateTime ReceivedAt);
public sealed record InvoiceEvidence(InvoiceRecord Document, string Format, string Digest, InvoiceAttempt[] Attempts,
    SentInvoice? Receipt, ElectronicFormat? Hybrid = null);
public sealed record InvoiceSummary(Guid Id, long Revision, string Kind, string Status, string OrderNumber,
    string Subject, string Recipient, string Gross, DateTime UpdatedAt, DateOnly? NextDate, string? LastNumber,
    PaymentSummary? Payment = null);
public sealed record InvoicePage(InvoiceSummary[] Items, Guid? Next, InvoiceRule[] Rules, long LastSequence);
public sealed record FileState(Guid Id, long Revision, string Digest, string Status, InvoiceTerms Terms,
    Guid PreparedBy, InvoiceReview? Approval, DateOnly? NextDate, InvoiceAudit[] History, InvoiceEvidence[] Invoices,
    ProgressAccount? Balance, CorrectionAccount? Corrections = null, PaymentView? Account = null);

public interface IInvoicePrinter
{
    byte[] Print(InvoiceRecord invoice, bool hybrid = false);
}

public partial interface IBilling
{
    Task<DraftRule[]> DraftRules(Guid tenant, Guid company, Guid customer, Guid order, DraftRuleKey key, CancellationToken ct);
    Task<BillingIndex> Index(Guid tenant, CancellationToken ct);
    Task<InvoicePage> List(Guid tenant, Guid company, Guid? after, CancellationToken ct);
    Task<InvoiceRule> Configure(Guid tenant, Guid company, SetInvoiceRule input, CancellationToken ct);
    Task<RecipientCheck> Recipient(Guid tenant, Guid company, Guid customer, CancellationToken ct);
    Task<InvoiceRoute> Verify(Guid tenant, Guid company, Guid customer, SetInvoiceRecipient input, CancellationToken ct);
    Task<InvoiceInput> Source(Guid tenant, Guid company, Guid customer, Guid order, CancellationToken ct);
    Task<FileState> Create(Guid tenant, Guid company, NewInvoice input, CancellationToken ct);
    Task<FileState> Read(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<FileState> Revise(Guid tenant, Guid company, Guid id, InvoiceAction input, CancellationToken ct);
    Task<FileState> RecordPayment(Guid tenant, Guid company, Guid id, RecordInvoicePayment input, CancellationToken ct);
    Task<FileState> Run(Guid tenant, Guid company, Guid id, InvoiceTrigger input, CancellationToken ct);
    Task<InvoiceEvidence> Dispatch(Guid tenant, Guid company, Guid invoice, DispatchInvoice input, CancellationToken ct);
    Task<InvoiceCopy> Download(Guid tenant, Guid company, Guid invoice, bool delivered, CancellationToken ct);
}
