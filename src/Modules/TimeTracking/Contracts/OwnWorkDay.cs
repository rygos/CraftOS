namespace CraftOS.TimeTracking.Contracts.V1;

public sealed record AppliedWorkModel(Guid ModelId, long ModelRevision, string Name, Guid AssignmentId,
    long AssignmentRevision, DateOnly From, DateOnly? UntilExclusive,
    bool CreditWork, bool CreditTravel, bool CreditBreak, int MaximumShiftMinutes, int MinimumRestMinutes);

public sealed record WorkWarning(string Kind, DateTime Start, DateTime End, string ActualTicks, string LimitTicks)
{
    public string Reference { get; init; } = "";
    public bool Acknowledged { get; init; }
}
public sealed record WorkShiftCheck(Guid SheetId, long Version, DateTime Start, DateTime End, bool RulesClear,
    string? RestTicks, WorkWarning[] Warnings);

public sealed record WorkDayView(DateOnly Day, DateTime Start, DateTime End, DateTime EvaluatedAt, string Status,
    AppliedWorkModel? Model, DurationTicks TotalsTicks, string GapsTicks, string? TargetTicks, string? CreditedTicks,
    string? DifferenceTicks, string? OvertimeTicks, WorkShiftCheck[] Shifts);

public interface IOwnWorkDay
{
    Task<WorkDayView> Evaluate(Guid tenant, Guid company, DateOnly day, CancellationToken ct);
}
