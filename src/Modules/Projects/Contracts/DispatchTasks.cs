namespace CraftOS.Projects.Contracts.V1;

// The target is resolved inside the protected plan, once Scheduling has locked its booking and staff.
public sealed record DispatchTask(AssignedOrderTask Task, bool Direct);
public delegate DispatchTask[] ReleasedTasks(Guid userId, Guid membershipId);

public interface IDispatchTasks
{
    Task<T> WithReleasedTasks<T>(Guid tenant, Guid company, Guid customer, Guid project, bool assigning,
        Func<long, ReleasedTasks, Task<T>> read, CancellationToken ct);
}
