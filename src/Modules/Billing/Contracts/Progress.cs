using System.Text.Json.Serialization;

namespace CraftOS.Billing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProgressDraft(string? Kind, string? CumulativeNet, string? Description,
    Guid[] PreviousIds, string? BalanceDigest, [property: JsonRequired] bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecordInvoicePayment(Guid RequestId, Guid InvoiceId, string? BalanceDigest, string? Reference,
    DateOnly PaidOn, string? Amount, [property: JsonRequired] bool Confirmed);

public sealed record InvoicePayment(Guid Id, Guid InvoiceId, string Reference, DateOnly PaidOn, string Amount,
    Guid ActorId, DateTime OccurredAt);

public sealed record ProgressItem(Guid Id, string Kind, string Number, DateOnly IssuedOn, DateOnly ServiceDate,
    string CumulativeNet, InvoiceTotals Totals, string PaidNet, string PaidTax, string PaidGross, string OpenGross,
    bool Superseded);

public sealed record ProgressAccount(string? Digest, ProgressItem[] Items, InvoicePayment[] Payments,
    string PaidGross, string OpenGross, string ClosedNet, string CreditGross, string SeparateOpenGross);

public sealed record InvoiceSettlement(string Kind, string Description, string CumulativeNet, string ClosedNet,
    string CreditNet, string CreditTax, string CreditGross, string PaidGross, string SeparateOpenGross,
    string OpenGross, ProgressItem[] Previous, string? BalanceDigest);
