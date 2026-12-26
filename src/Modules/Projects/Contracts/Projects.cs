using System.Text.Json.Serialization;

namespace CraftOS.Projects.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewProject(Guid CompanyId, string? Number, string? Name, Guid? RequestId = null,
    long? SeriesRevision = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetProjectSeries(long Revision, string? Mode, string? Pattern, int Digits, long First,
    string? Reason, string? Preview = null, bool Confirmed = false);

public sealed record ProjectSeriesView(long Revision, string Mode, string Pattern, int Digits, long First,
    long Next, string? Example, bool CanChange, bool Licensed);

public sealed record ProjectRecord(Guid Id, Guid CustomerId, Guid CompanyId, string Number, string Name);
public sealed record ProjectCompany(Guid Id, string Name);
public sealed record ProjectPage(ProjectRecord[] Items, Guid? Next, bool Edit, ProjectCompany[] Companies);

public interface IProjectDirectory
{
    Task<ProjectSeriesView> ProjectSettings(Guid tenantId, Guid companyId, CancellationToken ct);
    Task<SeriesPreview> PreviewProjectSeries(Guid tenantId, Guid companyId, SetProjectSeries input, CancellationToken ct);
    Task<ProjectSeriesView> ConfigureProjectSeries(Guid tenantId, Guid companyId, SetProjectSeries input, CancellationToken ct);
    Task<ProjectRecord> Create(Guid tenantId, Guid customerId, NewProject input, CancellationToken ct);
    Task<ProjectRecord> Project(Guid tenantId, Guid customerId, Guid projectId, Guid? propertyId, CancellationToken ct);
    Task<ProjectPage> List(Guid tenantId, Guid customerId, Guid? after, CancellationToken ct);
}
