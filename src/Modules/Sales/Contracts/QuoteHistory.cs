using System.Text.Json.Serialization;

namespace CraftOS.Sales.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuoteAdjustment(Guid ItemId, [property: JsonRequired] bool Selected,
    string? Quantity, string? UnitNet);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReissueLetters(DateOnly Issued, QuoteLetter? German, QuoteLetter? English);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviseQuote(Guid RequestId, Guid CompanyId, long BaseRevision, string? Reason,
    DateOnly ValidUntil, QuoteAdjustment[]? Changes, ReissueLetters? Letters,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool InternalFollowUp = false);

public sealed record QuoteHistoryEntry(long Revision, long? ParentRevision, string? Reason,
    string Title, DateOnly Issued, DateOnly ValidUntil, Guid ActorId, DateTime OccurredAt);

public sealed record QuoteHistory(long Current, bool CanRevise, QuoteHistoryEntry[] Items, long? Next,
    long? AcceptedRevision, bool CanFollowUp);
