using System.Text.Json.Serialization;

namespace CraftOS.Projects.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InspectionChange(Guid RequestId, [property: JsonRequired] long Revision,
    HandoverInput? Handover, DefectInput? Defect, ReassignInput? Reassign, RepairInput? Repair,
    RepairReview? Review, WarrantyInput? Warranty);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HandoverPoint([property: JsonRequired] int X, [property: JsonRequired] int Y);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HandoverInput(string? Kind, DateOnly Date, Guid[]? PackageIds, string? Scope,
    string? Reservations, string? SignedName, HandoverPoint[][]? Ink, [property: JsonRequired] bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InspectionPhoto(Guid DocumentId, Guid VersionId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DefectInput(Guid HandoverId, Guid PackageId, DateOnly Found, string? Place, string? Description,
    Guid ResponsibleId, DateOnly Due, InspectionPhoto? Photo);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReassignInput(Guid DefectId, Guid ResponsibleId, DateOnly Due, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RepairInput(Guid DefectId, DateOnly Date, string? Work, InspectionPhoto? Photo);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RepairReview(Guid DefectId, DateOnly Date, [property: JsonRequired] bool Accepted, string? Note);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WarrantyInput(Guid HandoverId, Guid PackageId, string? Basis, string? Reference,
    DateOnly? Start, DateOnly? End, string? Reason);

public sealed record InspectionAccess(bool Record, bool Proof, bool Defects, bool Report, bool Verify,
    bool Warranty, bool Photos);
public sealed record AcceptedPart(Guid PackageId, string Title, string Trade, Guid SiteId, string Site,
    Guid OriginalId, DateOnly OriginalDate);
public sealed record Handover(Guid Id, string Kind, DateOnly Date, string Scope, string? Reservations,
    AcceptedPart[] Parts, Guid ActorId, DateTime OccurredAt);
public sealed record HandoverProof(Guid HandoverId, string SignedName, HandoverPoint[][]? Ink, string Digest);
public sealed record InspectionImage(Guid DocumentId, Guid VersionId, long Version, string Digest);
public sealed record DefectEvent(string Action, DateOnly Date, string Note, ProjectPerson Responsible, DateOnly Due,
    Guid ActorId, DateTime OccurredAt, InspectionImage? Photo, bool HasPhoto);
public sealed record DefectCase(Guid Id, Guid HandoverId, Guid PackageId, string Place, string Description,
    DateOnly Found, string State, ProjectPerson Responsible, DateOnly Due, DefectEvent[] History,
    bool CanReport, bool CanVerify);
public sealed record WarrantyEntry(Guid HandoverId, Guid PackageId, string Basis, string Reference, DateOnly? Start,
    DateOnly? End, string Reason, Guid ActorId, DateTime OccurredAt);
public sealed record InspectionLog(InspectionAccess Rights, Handover[] Handovers, DefectCase[] Defects,
    WarrantyEntry[] Warranties, DateOnly Today);

public interface IInspectionSeal
{
    string Protect(Guid tenant, Guid project, Guid handover, string value);
    string Unprotect(Guid tenant, Guid project, Guid handover, string value);
}

public interface IInspectionPhotos
{
    Task<InspectionImage> Resolve(Guid tenant, Guid customer, Guid project, Guid site, InspectionPhoto photo,
        CancellationToken ct);
}

public interface IProjectInspections
{
    Task<ProjectFile> Record(Guid tenantId, Guid customerId, Guid projectId, InspectionChange input,
        IInspectionPhotos photos, CancellationToken ct);
    Task<HandoverProof> Proof(Guid tenantId, Guid customerId, Guid projectId, Guid handoverId, CancellationToken ct);
}
