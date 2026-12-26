namespace CraftOS.Projects.Contracts.V1;

// The target is resolved inside the protected plan, once Scheduling has locked its booking and staff.
public sealed record DispatchTask(AssignedOrderTask Task, bool Direct);
public delegate DispatchTask[] ReleasedTasks(Guid userId, Guid membershipId);

public sealed record DispatchLookup(Guid Customer, Guid Project, Guid Task, Guid Site);
public sealed record DispatchSiteLabels(Guid CustomerId, Guid SiteId, string CustomerName, long CustomerRevision,
    string SiteName, long SiteRevision);
public sealed record DispatchRelease(Guid Tenant, Guid Company, Guid User, Guid Membership, Guid Customer,
    Guid Project, long Revision, DispatchTask Match, DispatchSiteLabels? Labels = null);

public interface IDispatchTasks
{
    Task<T> WithSelectedTaskLabels<T>(Guid tenant, Guid company, DispatchLookup key,
        Func<DispatchRelease[], Task<T>> read, CancellationToken ct);
    Task<T> WithSelectedTasks<T>(Guid tenant, Guid company, DispatchLookup[] keys,
        Func<DispatchRelease[], Task<T>> read, CancellationToken ct);
    Task<T> WithReleasedTasks<T>(Guid tenant, Guid company, Guid customer, Guid project, bool assigning,
        Func<long, ReleasedTasks, Task<T>> read, CancellationToken ct);
}
