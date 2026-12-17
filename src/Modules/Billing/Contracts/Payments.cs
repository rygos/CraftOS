using System.Text.Json.Serialization;

namespace CraftOS.Billing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PaymentPortion(int Days, string Amount);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PaymentPlan(string Mode, int? DiscountDays = null, int? DiscountBasisPoints = null,
    PaymentPortion[]? Instalments = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CollectionSchedule(int ReminderAfter, int FirstAfter, int SecondAfter);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PaymentCommand(Guid RequestId, long Revision, string? Digest, string? Action,
    [property: JsonRequired] bool Confirmed, string? Reason = null, PaymentPlan? Plan = null,
    CollectionSchedule? Schedule = null, string? Amount = null, string? Reference = null,
    DateOnly? PaidOn = null, string? Channel = null, DateOnly? TestDate = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TestPaymentReply(Guid IntentId, string Status, [property: JsonRequired] bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProviderNotice(Guid IntentId, string Channel, string InvoiceNumber, string Reference, string Status,
    string Amount, string Currency, DateOnly Date, string Signature);

public sealed record PaymentRate(int Number, DateOnly DueOn, string Amount, string Paid, string Open);
public sealed record PaymentDiscount(DateOnly Until, int BasisPoints, string Basis, string Amount, string Discounted,
    bool Available);
public sealed record InvoiceClaim(DateOnly DueOn, string Gross, string Paid, string DiscountApplied, string Open,
    string PayNow, string Overdue, PaymentDiscount? Discount, PaymentRate[] Rates);
public sealed record PaymentNotice(int Stage, DateOnly DueOn, string Amount, string Channel, string Destination,
    string Subject, string Message, Guid ReceiptId, string Digest);
public sealed record PaymentEvent(long Revision, Guid Id, string Kind, Guid ActorId, DateTime OccurredAt, DateOnly BusinessDate,
    string? Reason = null, PaymentPlan? Plan = null, CollectionSchedule? Schedule = null, string? Amount = null,
    string? Discount = null, string? Reference = null, string? Channel = null, DateOnly? PaidOn = null,
    Guid? IntentId = null, PaymentNotice? Notice = null);
public sealed record PaymentSummary(string Status, string Open, DateOnly DueOn, bool Suspended, bool Pending,
    bool ReminderDue);
public sealed record PaymentView(Guid InvoiceId, string InvoiceNumber, long Revision, string Digest, DateOnly Today,
    string Status, bool Active, bool Suspended, PaymentPlan? Plan, InvoiceClaim Claim, CollectionSchedule? Schedule,
    int NextStage, DateOnly? NextDate, PaymentEvent? Intent, PaymentEvent[] History, bool TestMode);
public sealed record TransferSlip(string Name, string Iban, string Reference, string Amount, string? Error, byte[]? Png);
public sealed record BankTransfer(string Name, string Iban, string Reference, string Amount, string? Error, string? Payload);

public interface IPaymentRenderer
{
    byte[] Render(string payload);
}

public partial interface IBilling
{
    Task<PaymentView> Receivable(Guid tenant, Guid company, Guid invoice, CancellationToken ct);
    Task<PaymentView> Payment(Guid tenant, Guid company, Guid invoice, PaymentCommand input, CancellationToken ct);
    Task<ProviderNotice> TestReply(Guid tenant, Guid company, Guid invoice, TestPaymentReply input, CancellationToken ct);
    Task<PaymentView> ConfirmPayment(Guid tenant, Guid company, Guid invoice, ProviderNotice input, CancellationToken ct);
    Task<TransferSlip> TransferCode(Guid tenant, Guid company, Guid invoice, CancellationToken ct);
}
