using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public sealed partial class OrderRegister : IAssignedOrders
{
    Task<T> IAssignedOrders.WithAssignedOrders<T>(Guid tenant, Guid company, Guid customer, Guid project,
        AssignedOrderCursor? after, Func<AssignedOrderPage, Task<T>> read, CancellationToken ct) =>
        WithCurrentPlan(tenant, company, customer, project, (scope, _, state, active) =>
            read(AssignedPage(state, active, scope.ActorId, scope.MembershipId, after)), ct);

    internal static AssignedOrderPage AssignedPage(WorkState state, HashSet<Guid> active, Guid user,
        Guid membership, AssignedOrderCursor? after)
    {
        if (user == Guid.Empty || membership == Guid.Empty) throw Denied();
        if (after != null && (after.TaskId == Guid.Empty || after.Revision <= 0)) throw BadPlan();

        // Neither ownership nor responsibility for a package or order replaces a task assignment.
        bool Assigned(ProjectActivity row)
        {
            if (!row.Open || state.Tasks[row.TaskId].Responsible.UserId != user) return false;
            var readers = state.Sites[row.SiteId].Readers;
            return readers.Length == 0 || readers.Any(r => r.MembershipId == membership && r.Person.UserId == user);
        }

        var visible = Activities(state, active).Where(Assigned);
        if (after != null)
        {
            if (!visible.Any(a => a.TaskId == after.TaskId)) throw Unknown();
            if (after.Revision != state.Revision) throw Stale();
            visible = visible.Where(a => a.TaskId.CompareTo(after.TaskId) > 0);
        }
        const int limit = 25;
        var page = visible.OrderBy(a => a.TaskId).Take(limit + 1)
            .Select(a => new AssignedOrderTask(a.TaskId, a.PackageId, a.OrderId, a.OrderNumber, a.SiteId)).ToArray();
        return new(page.Length == 0 ? null : state.Revision, page.Take(limit).ToArray(),
            page.Length > limit ? new(state.Revision, page[limit - 1].TaskId) : null);
    }
}
