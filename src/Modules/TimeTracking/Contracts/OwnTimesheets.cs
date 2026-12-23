using System.Text.Json.Serialization;

namespace CraftOS.TimeTracking.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OwnInterval(string? Kind, string? Start, string? End);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecordOwnTime(Guid RequestId, string? Start, string? End, OwnInterval?[]? Intervals);

public sealed record RecordedInterval(string Kind, DateTime Start, DateTime End);
public sealed record DurationTicks(string Work, string Travel, string Break);
public sealed record OwnTimesheet(Guid Id, DateTime Start, DateTime End, RecordedInterval[] Intervals,
    DurationTicks TotalsTicks);
public sealed record RecordingResult(OwnTimesheet Sheet, bool Created);
public sealed record TimesheetSummary(Guid Id, DateTime Start, DateTime End);
public sealed record OwnTimesheetPage(TimesheetSummary[] Items, Guid? Next, bool CanRecord)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanViewAllocations { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanViewCorrections { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanReviewCorrections { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanEvaluateDay { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanReviewWarnings { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanSubmitPeriods { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanReviewPeriods { get; init; }
}

public interface IOwnTimesheets
{
    Task<RecordingResult> Record(Guid tenant, Guid company, RecordOwnTime input, CancellationToken ct);
    Task<OwnTimesheet> Read(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<OwnTimesheetPage> List(Guid tenant, Guid company, Guid? before, CancellationToken ct);
}
