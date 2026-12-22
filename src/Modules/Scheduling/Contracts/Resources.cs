using System.Text.Json.Serialization;

namespace CraftOS.Scheduling.Contracts.V1;

public sealed record ResourceAccess(CalendarLabel[] Companies, bool CanBook, bool CanManage);
public sealed record AvailableWorker(Guid Id, string Name, string Number, string Job, Guid? TeamId, bool Free);
public sealed record ResourceReceipt(Guid Id, long Revision);
public sealed record ResourceLine(Guid Id, long Revision, CalendarLabel Owner, string Name, string Kind,
    int Capacity, int Used, int Free, Guid[] SharedWith);
public sealed record ResourceReservation(Guid Id, string Title, DateTime StartUtc, DateTime EndUtc,
    string Lead, string? Team, string[] Items)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DutyType { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool QualificationReview { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AvailabilityReview { get; init; }
}
public sealed record DutyGap(DateTime StartUtc, DateTime EndUtc);
public sealed record DutyGaps(DutyGap[] Standby, DutyGap[] Emergency)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Uncertain { get; init; }
}
public sealed record ResourcePage(WorkWindow Window, CalendarLabel[] Branches, CalendarLabel[] Teams,
    AvailableWorker[] People, ResourceLine[] Resources, ResourceReservation[] Reservations)
{
    public DutyGaps? DutyGaps { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CalendarLabel[]? QualificationTypes { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewResource(string? Name, string? Kind, int Capacity, Guid[]? SharedWith);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ShareResource(long Revision, Guid[]? SharedWith);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkWindow(DateOnly Day, string? At, int Minutes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WeatherSample(Guid BranchId, WorkWindow? Window, DateTime IssuedUtc,
    bool Rain, int Wind, int Temperature);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WeatherCriteria(bool Dry, int MaxWind, int MinTemperature);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ResourceDemand(Guid ResourceId, int Quantity);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkResources(Guid? TeamId, string? RequiredJob, WeatherCriteria? Weather, ResourceDemand[]? Items)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DutyType { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? RequiredQualificationId { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkRequest(Guid EmployeeId, Guid? BranchId, WorkResources? Requirements);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PreviewWork(WorkRequest? Work, WorkWindow? First, int Count, int IntervalMinutes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReserveWork(Guid RequestId, string? Title, WorkRequest? Work, WorkWindow? Window);
public sealed record Proposal(WorkWindow Window, string Weather, string? Conflict);
public sealed record ProposalPage(Proposal[] Suggestions, Proposal[] Excluded);

public interface IResourcePlanning
{
    Task<ResourceAccess> ResourceRights(Guid tenant, CancellationToken ct);
    Task<ResourcePage> Capacity(Guid tenant, Guid company, DateOnly? day, string? at, int? minutes, CancellationToken ct);
    Task<ResourceReceipt> Register(Guid tenant, Guid company, NewResource input, CancellationToken ct);
    Task<ResourceReceipt> Share(Guid tenant, Guid company, Guid id, ShareResource input, CancellationToken ct);
    Task<Guid> Report(Guid tenant, Guid company, WeatherSample input, CancellationToken ct);
    Task<ProposalPage> Preview(Guid tenant, Guid company, PreviewWork input, CancellationToken ct);
    Task<CalendarEntry> Reserve(Guid tenant, Guid company, ReserveWork input, CancellationToken ct);
}
