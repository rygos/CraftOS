using System.Text.Json.Serialization;

namespace CraftOS.HumanResources.Contracts.V1;

// All seven values and all three switches are explicit. Zero/false must not stand in for omitted input.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WeekTargets(
    [property: JsonRequired] int Monday, [property: JsonRequired] int Tuesday,
    [property: JsonRequired] int Wednesday, [property: JsonRequired] int Thursday,
    [property: JsonRequired] int Friday, [property: JsonRequired] int Saturday,
    [property: JsonRequired] int Sunday)
{
    public int For(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => Monday,
        DayOfWeek.Tuesday => Tuesday,
        DayOfWeek.Wednesday => Wednesday,
        DayOfWeek.Thursday => Thursday,
        DayOfWeek.Friday => Friday,
        DayOfWeek.Saturday => Saturday,
        DayOfWeek.Sunday => Sunday,
        _ => throw new ArgumentOutOfRangeException(nameof(day))
    };
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkModelInput(string Name, WeekTargets Targets,
    [property: JsonRequired] bool CreditWork, [property: JsonRequired] bool CreditTravel,
    [property: JsonRequired] bool CreditBreak, int MaximumShiftMinutes, int MinimumRestMinutes);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkAssignmentInput(Guid ModelId, long ModelRevision, DateOnly From,
    [property: JsonRequired] DateOnly? UntilExclusive);

public sealed record WorkModelVersion(Guid Id, long Revision, WorkModelInput Details,
    Guid ActorMembershipId, DateTime OccurredAt);

// Internal HR → TimeTracking projection for the report weekday. No actor, staff details or history.
public sealed record AssignedWorkModel(Guid AssignmentId, long AssignmentRevision, DateOnly From,
    DateOnly? UntilExclusive, Guid ModelId, long ModelRevision, string Name, int TargetMinutes,
    bool CreditWork, bool CreditTravel, bool CreditBreak, int MaximumShiftMinutes, int MinimumRestMinutes);

public sealed record WorkAssignmentVersion(Guid Id, long Revision, WorkAssignmentInput Details, bool Revoked,
    Guid ActorMembershipId, DateTime OccurredAt);
