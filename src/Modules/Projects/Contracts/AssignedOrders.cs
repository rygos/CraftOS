namespace CraftOS.Projects.Contracts.V1;

// Project-side selection only. A task assignment does not establish an order's branch.
public sealed record AssignedOrderTask(Guid TaskId, Guid PackageId, Guid OrderId, string OrderNumber, Guid SiteId);
public sealed record AssignedOrderCursor(long Revision, Guid TaskId);
public sealed record AssignedOrderPage(long? Revision, AssignedOrderTask[] Items, AssignedOrderCursor? Next);

public interface IAssignedOrders
{
    Task<T> WithAssignedOrders<T>(Guid tenant, Guid company, Guid customer, Guid project,
        AssignedOrderCursor? after, Func<AssignedOrderPage, Task<T>> read, CancellationToken ct);
}
