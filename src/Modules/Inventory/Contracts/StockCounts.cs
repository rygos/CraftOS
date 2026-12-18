using System.Text.Json.Serialization;

namespace CraftOS.Inventory.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ScanPlace(Guid PlaceId, string? Kind, string? Code);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EnterCount(Guid RequestId, ScanPlace? Scan, Guid AccountId, Guid LabelId,
    long Sequence, long Tracking, string? Quantity, string? Reason, string? Serial = null, string? Batch = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RepeatCount(Guid RequestId, long Revision, long Sequence, string? Quantity, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviewCount(Guid RequestId, long Revision, string? Decision, string? Reason);

public sealed record CountLabel(Guid AccountId, Guid LabelId, Guid PlaceId, StockArticle Article, string Unit,
    long Sequence, long Tracking, bool NeedsSerial, bool NeedsBatch, string? Serial, string? Batch);
public sealed record CountEvent(long Revision, long Sequence, string Expected, string Counted, string Difference,
    string Action, string Reason, long? Posting, Guid Actor, DateTime RecordedAt);
public sealed record CountRow(Guid Id, Guid AccountId, Guid PlaceId, StockArticle Article, string Unit,
    string? Serial, string? Batch, CountEvent Latest, bool Closed);
public sealed record CountPage(CountRow[] Items, Guid? Next, bool Record, bool Approve);
public sealed record CountFile(CountRow Row, long CurrentSequence, bool Stale, bool CanRecount, bool CanReview,
    bool Participated, CountEvent[] History, long? Earlier);

public interface IStockCounts
{
    Task<CountPage> Counts(Guid tenant, Guid company, Guid warehouse, bool closed, Guid? after, CancellationToken ct);
    Task<CountFile> Count(Guid tenant, Guid company, Guid warehouse, Guid id, long? before, CancellationToken ct);
    Task<CountLabel> Scan(Guid tenant, Guid company, Guid warehouse, ScanPlace input, CancellationToken ct);
    Task<CountFile> Enter(Guid tenant, Guid company, Guid warehouse, EnterCount input, CancellationToken ct);
    Task<CountFile> Recount(Guid tenant, Guid company, Guid warehouse, Guid id, RepeatCount input, CancellationToken ct);
    Task<CountFile> Review(Guid tenant, Guid company, Guid warehouse, Guid id, ReviewCount input, CancellationToken ct);
}
