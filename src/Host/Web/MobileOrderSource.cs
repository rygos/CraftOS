using CraftOS.Identity.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using CraftOS.Scheduling.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class MobileOrderSource(RequestActor actor, IActiveSession session, ICompanyBinding binding,
    IAccountRegistry accounts, IDispatchTasks projects) : IMobileOrderSource
{
    public bool IsSession => actor.Kind == AccessKind.Session;

    public Task CheckSession(CancellationToken ct) => session.Check(ct);

    public async Task<bool> Active(Guid tenant, Guid company, Guid user, Guid membership, CancellationToken ct) =>
        await binding.Matches(tenant, company, user, membership, ct) && await accounts.IsEnabled(actor.UserId, user, ct);

    public Task<T> WithSelection<T>(Guid tenant, Guid company, MobileTaskKey[] keys,
        Func<MobileTaskRelease[], Task<T>> read, CancellationToken ct) =>
        projects.WithSelectedTasks(tenant, company,
            keys.Select(k => new DispatchLookup(k.Customer, k.Project, k.Task, k.Site)).ToArray(),
            rows => read(rows.Select(r => new MobileTaskRelease(r.Tenant, r.Company, r.User, r.Membership,
                r.Customer, r.Project, r.Revision, new(r.Match.Task.TaskId, r.Match.Task.PackageId,
                    r.Match.Task.OrderId, r.Match.Task.OrderNumber, r.Match.Task.SiteId, r.Match.Direct))).ToArray()), ct);

    public Task<T> WithProject<T>(Guid tenant, Guid company, Guid customer, Guid project, bool assigning,
        Func<long, MobileTasks, Task<T>> action, CancellationToken ct) =>
        projects.WithReleasedTasks(tenant, company, customer, project, assigning, (revision, select) =>
            action(revision, (user, membership) => select(user, membership).Select(row =>
                new ReleasedTask(row.Task.TaskId, row.Task.PackageId, row.Task.OrderId, row.Task.OrderNumber,
                    row.Task.SiteId, row.Direct)).ToArray()), ct);
}
