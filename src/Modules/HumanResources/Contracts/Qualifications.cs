using System.Text.Json.Serialization;

namespace CraftOS.HumanResources.Contracts.V1;

public sealed record QualificationLabel(Guid Id, string Name);
public sealed record QualificationType(Guid Id, long Revision, string Name, bool Active);
public sealed record QualificationVersion(Guid Id, long Revision, Guid QualificationId, string Name,
    DateOnly ValidFrom, DateOnly ValidThrough, bool Revoked, Guid ActorMembershipId, DateTime OccurredAt);
public sealed record QualificationFile(QualificationType[] Types, QualificationVersion[] History);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewQualificationType(string? Name);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviseQualificationType(long Revision, string? Name, bool? Active);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AssignQualification(Guid QualificationId, long KindRevision, DateOnly ValidFrom, DateOnly ValidThrough);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CorrectQualification(long Revision, DateOnly ValidFrom, DateOnly ValidThrough);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RevokeQualification(long Revision);

public interface IQualificationDirectory
{
    Task<QualificationType[]> Types(Guid tenant, Guid company, CancellationToken ct);
    Task<QualificationType> CreateType(Guid tenant, Guid company, NewQualificationType input, CancellationToken ct);
    Task<QualificationType> ReviseType(Guid tenant, Guid company, Guid id, ReviseQualificationType input, CancellationToken ct);
    Task<QualificationFile> History(Guid tenant, Guid company, Guid employee, CancellationToken ct);
    Task<QualificationVersion> Assign(Guid tenant, Guid company, Guid employee, AssignQualification input, CancellationToken ct);
    Task<QualificationVersion> Correct(Guid tenant, Guid company, Guid employee, Guid id, CorrectQualification input,
        CancellationToken ct);
    Task<QualificationVersion> Revoke(Guid tenant, Guid company, Guid employee, Guid id, RevokeQualification input,
        CancellationToken ct);
}
