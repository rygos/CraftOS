namespace CraftOS.Projects.Contracts.V1;

// Scoped read contract. No project values, contacts, assignees or reader lists.
public sealed record ProjectActivity(Guid TaskId, string Title, Guid PackageId, string Package,
    Guid OrderId, string OrderNumber, Guid SiteId, string Site, bool Open);
public sealed record ActivityPlan(ProjectRecord Project, long Revision, ProjectActivity[] Activities);

public interface IProjectActivities
{
    Task<T> WithPlan<T>(Guid tenant, Guid company, Guid customer, Guid project,
        Func<ActivityPlan, Task<T>> action, CancellationToken ct);
}
