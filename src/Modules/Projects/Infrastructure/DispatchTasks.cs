using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public sealed partial class OrderRegister : IDispatchTasks
{
    Task<T> IDispatchTasks.WithReleasedTasks<T>(Guid tenant, Guid company, Guid customer, Guid project,
        bool assigning, Func<long, ReleasedTasks, Task<T>> read, CancellationToken ct) =>
        WithCurrentPlan(tenant, company, customer, project, (scope, _, state, active) =>
        {
            var partial = state.Sites.Values.Any(s => !s.Visible(scope));
            if (assigning && !Rights(scope, partial, state.Closure != null).Edit) throw Denied();

            DispatchTask[] Select(Guid user, Guid membership)
            {
                if (user == Guid.Empty || membership == Guid.Empty ||
                    !assigning && (user != scope.ActorId || membership != scope.MembershipId)) throw Denied();
                return Activities(state, active).Where(a => a.Open &&
                        Permitted(state.Sites[a.SiteId], user, membership))
                    .Select(a => new DispatchTask(new(a.TaskId, a.PackageId, a.OrderId, a.OrderNumber, a.SiteId),
                        state.Tasks[a.TaskId].Responsible.UserId == user)).ToArray();
            }

            return read(state.Revision, Select);
        }, ct);

    private static bool Permitted(AssignedSite site, Guid user, Guid membership) =>
        site.Readers.Length == 0 || site.Readers.Any(p => p.MembershipId == membership && p.Person.UserId == user);
}
