using System.Text.Json.Serialization;

namespace CraftOS.HumanResources.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviseWorkModel(long Revision, WorkModelInput? Details);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviseWorkAssignment(long Revision, WorkAssignmentInput? Details);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RevokeWorkAssignment(long Revision);

public interface IWorkModelDirectory
{
    Task<WorkModelVersion[]> Models(Guid tenant, Guid company, CancellationToken ct);
    Task<WorkModelVersion> CreateModel(Guid tenant, Guid company, WorkModelInput input, CancellationToken ct);
    Task<WorkModelVersion> ReviseModel(Guid tenant, Guid company, Guid id, ReviseWorkModel input, CancellationToken ct);
    Task<WorkAssignmentVersion[]> Assignments(Guid tenant, Guid company, Guid employee, CancellationToken ct);
    Task<WorkAssignmentVersion> AssignModel(Guid tenant, Guid company, Guid employee, WorkAssignmentInput input,
        CancellationToken ct);
    Task<WorkAssignmentVersion> ReviseAssignment(Guid tenant, Guid company, Guid employee, Guid id,
        ReviseWorkAssignment input, CancellationToken ct);
    Task<WorkAssignmentVersion> RevokeAssignment(Guid tenant, Guid company, Guid employee, Guid id,
        RevokeWorkAssignment input, CancellationToken ct);
}

// Internal only. The caller holds the shared personnel lock. HR rechecks the current personal binding.
public interface IOwnWorkModels
{
    Task<AssignedWorkModel[]> ForDay(Guid tenant, Guid company, Guid employee, DateOnly day,
        DateOnly first, DateOnly last, CancellationToken ct);
}
