using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

public sealed partial class OrderRegister : IProjectActivities
{
    public Task<T> WithPlan<T>(Guid tenant, Guid company, Guid customer, Guid project,
        Func<ActivityPlan, Task<T>> action, CancellationToken ct) =>
        WithCurrentPlan(tenant, company, customer, project, (_, record, state, active) =>
            action(new(record, state.Revision, Activities(state, active).ToArray())), ct);

    private Task<T> WithCurrentPlan<T>(Guid tenant, Guid company, Guid customer, Guid project,
        Func<CustomerScope, ProjectRecord, WorkState, HashSet<Guid>, Task<T>> read, CancellationToken ct) =>
        properties.WithActiveSites(tenant, customer, (scope, activeSites) =>
        {
            if (!scope.Rights.Activity.ReadProjects || !scope.Rights.Activity.ReadOrders) throw Denied();
            return Transaction(scope, "directory", async () =>
            {
                var key = $"{tenant:N}/{project:N}";
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.project_plan'), hashtext({key}))", ct);
                var row = await Projects(scope, customer)
                    .SingleOrDefaultAsync(p => p.Id == project && p.CompanyId == company, ct) ?? throw Unknown();
                var record = Entry(row);
                var state = await LoadFile(tenant, record, ct);
                var visible = state.Sites.Values.Where(s => s.Visible(scope)).Select(s => s.Id).ToArray();
                var active = (await activeSites(visible)).ToHashSet();
                return await read(scope, record, state, active);
            }, ct, currentPlan: true);
        }, ct);

    private static IEnumerable<ProjectActivity> Activities(WorkState state, HashSet<Guid> active)
    {
        foreach (var task in state.Tasks.Values.Where(t => t.Kind == "task"))
        {
            // The journal binds each package to an immutable suborder and site.
            if (!state.Packages.TryGetValue(task.PackageId, out var package) ||
                !active.Contains(package.SiteId) || package.OrderId is not Guid orderId ||
                !state.Orders.TryGetValue(orderId, out var order)) continue;
            yield return new(task.Id, task.Title, package.Id, package.Title, order.Id, order.Number,
                package.SiteId, state.Sites[package.SiteId].Name,
                state.Closure is null && !package.Done && !task.Done);
        }
    }
}
