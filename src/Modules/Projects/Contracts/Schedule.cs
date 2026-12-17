using System.Text.Json.Serialization;

namespace CraftOS.Projects.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhaseInput(Guid? Id, string? Title);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkStep(string? Title, [property: JsonRequired] bool Done);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TaskInput(Guid? Id, Guid PhaseId, Guid PackageId, string? Kind, string? Title,
    Guid ResponsibleId, DateOnly Earliest, int Days, Guid[]? Predecessors, WorkStep[]? Steps,
    [property: JsonRequired] bool Done);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DelayInput(Guid TaskId, DateOnly On, int Days, string? Cause);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeadlineInput(Guid MilestoneId, DateOnly Date, string? Reference, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeadlineDecision(Guid RequestId, [property: JsonRequired] bool Approved, string? Note);

public sealed record WorkPhase(Guid Id, string Title);
public sealed record WorkTask(Guid Id, Guid PhaseId, Guid PackageId, string Kind, string Title, ProjectPerson Responsible,
    DateOnly Earliest, int Days, Guid[] Predecessors, WorkStep[] Steps, bool Done);
public sealed record WorkDelay(Guid TaskId, DateOnly On, int Days, string Cause, DateOnly Before, DateOnly After,
    Guid ActorId, DateTime RecordedAt);
public sealed record WorkDeadline(Guid Id, Guid MilestoneId, DateOnly Date, string Reference, string Reason,
    Guid ActorId, DateTime RequestedAt, string Status, Guid? ReviewerId, DateTime? ReviewedAt, string? Note);

public sealed record ScheduledWork(WorkTask Task, DateOnly Start, DateOnly End, int DelayDays,
    DateOnly? ContractDate, int? VarianceDays);
public sealed record ProjectSchedule(WorkPhase[] Phases, ScheduledWork[] Items, WorkDelay[] Delays,
    WorkDeadline[] Deadlines);
