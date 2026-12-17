using System.Text.Json.Serialization;

namespace CraftOS.Billing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PrepareCorrection(long Revision, string? Digest, Guid InvoiceId, string? InvoiceDigest,
    string? Action, string? Reason, [property: JsonRequired] bool Confirmed, string[]? NetAmounts = null);

public sealed record DocumentLink(Guid Id, string Number, DateOnly IssuedOn, string Digest);
public sealed record InvoiceCorrection(string Kind, long PreparedRevision, DocumentLink Source, DocumentLink? Cancellation, InvoiceLine[] Lines);
public sealed record AdjustmentEntry(Guid InvoiceId, string Number, DateOnly IssuedOn, string Kind,
    string? SourceNumber, string Net, string Tax, string Gross, string RunningGross);
public sealed record CorrectionAccount(AdjustmentEntry[] Entries, string Net, string Tax, string Gross, Guid? ActiveId);

public partial interface IBilling
{
    Task<FileState> Correct(Guid tenant, Guid company, Guid id, PrepareCorrection input, CancellationToken ct);
}
