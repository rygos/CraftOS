using System.Text.Json.Serialization;

namespace CraftOS.Projects.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewProject(Guid CompanyId, string? Number, string? Name, Guid? RequestId = null);

public sealed record ProjectRecord(Guid Id, Guid CustomerId, Guid CompanyId, string Number, string Name);
public sealed record ProjectCompany(Guid Id, string Name);
public sealed record ProjectPage(ProjectRecord[] Items, Guid? Next, bool Edit, ProjectCompany[] Companies);

public interface IProjectDirectory
{
    Task<ProjectRecord> Create(Guid tenantId, Guid customerId, NewProject input, CancellationToken ct);
    Task<ProjectRecord> Project(Guid tenantId, Guid customerId, Guid projectId, Guid? propertyId, CancellationToken ct);
    Task<ProjectPage> List(Guid tenantId, Guid customerId, Guid? after, CancellationToken ct);
}
