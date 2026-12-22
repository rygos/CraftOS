using System.Text.Json.Serialization;

namespace CraftOS.HumanResources.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AbsenceInput(string? Kind, bool? AllDay, DateOnly From, DateOnly Through,
    string? StartAt, string? EndAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorrectAbsence(long Revision, AbsenceInput? Details);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RevokeAbsence(long Revision);

public sealed record AbsenceVersion(Guid Id, long Revision, AbsenceInput Details, bool Revoked,
    Guid ActorMembershipId, DateTime OccurredAt);

public interface IAbsenceDirectory
{
    Task<AbsenceVersion[]> Absences(Guid tenant, Guid company, Guid employee, CancellationToken ct);
    Task<AbsenceVersion> Record(Guid tenant, Guid company, Guid employee, AbsenceInput input, CancellationToken ct);
    Task<AbsenceVersion> Correct(Guid tenant, Guid company, Guid employee, Guid id, CorrectAbsence input,
        CancellationToken ct);
    Task<AbsenceVersion> Revoke(Guid tenant, Guid company, Guid employee, Guid id, RevokeAbsence input,
        CancellationToken ct);
}

// Internal module boundary. No HTTP endpoint for these windows.
public sealed record PlanningBlock(Guid EmployeeId, DateTimeOffset StartUtc, DateTimeOffset EndUtc);

public interface IPlanningAvailability
{
    Task<PlanningBlock[]> Unavailable(Guid tenant, Guid company, Guid[] employees,
        DateTimeOffset start, DateTimeOffset endExclusive, CancellationToken ct);
}
