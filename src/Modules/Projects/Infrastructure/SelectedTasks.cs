using CraftOS.Projects.Contracts.V1;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

public sealed partial class OrderRegister
{
    Task<T> IDispatchTasks.WithSelectedTasks<T>(Guid tenant, Guid company, DispatchLookup[] keys,
        Func<DispatchRelease[], Task<T>> read, CancellationToken ct) =>
        properties.WithActiveSiteSets(tenant, keys.Select(k => k.Customer).Distinct().ToArray(),
            (scope, active) => ReadSelectedTasks(tenant, company, keys, scope, active, read, ct), ct);

    Task<T> IDispatchTasks.WithSelectedTaskLabels<T>(Guid tenant, Guid company, DispatchLookup key,
        Func<DispatchRelease[], Task<T>> read, CancellationToken ct) =>
        properties.WithActiveSiteLabels(tenant, key.Customer, key.Site, (scope, active, labels) =>
        {
            async Task<Guid[]> Active(Guid[] sites)
            {
                // Invoked only after the common selection has checked actual
                // project/site visibility and the explicit permitted reader.
                if (sites.Length == 0) return [];
                if (sites.Length != 1 || sites[0] != key.Site) throw Denied();
                return await active() ? [key.Site] : [];
            }

            return ReadSelectedTasks(tenant, company, [key], scope,
                new Dictionary<Guid, ActiveSiteSet> { [key.Customer] = Active }, async rows =>
                {
                    if (rows.Length == 0) return await read([]);
                    if (rows.Length != 1 || rows[0].Customer != key.Customer ||
                        rows[0].Match.Task.SiteId != key.Site) throw Denied();
                    // Only the exact active, permitted site and open selected
                    // task may trigger the held CRM label observation.
                    var exact = await labels();
                    if (exact is null || exact.CustomerId != key.Customer || exact.SiteId != key.Site)
                        return await read([]);
                    return await read([rows[0] with { Labels = new(exact.CustomerId, exact.SiteId, exact.CustomerName,
                        exact.CustomerRevision, exact.SiteName, exact.SiteRevision) }]);
                }, ct);
        }, ct);

    private Task<T> ReadSelectedTasks<T>(Guid tenant, Guid company, DispatchLookup[] keys, CustomerScope scope,
        IReadOnlyDictionary<Guid, ActiveSiteSet> active, Func<DispatchRelease[], Task<T>> read, CancellationToken ct)
    {
        if (keys.Length is 0 or > 27 || !scope.Companies.Any(c => c.Id == company) ||
            !scope.Rights.Activity.ReadProjects || !scope.Rights.Activity.ReadOrders) throw Denied();
        return Transaction(scope, "directory", async () =>
        {
            var result = new List<DispatchRelease>();
            foreach (var group in keys.GroupBy(k => (k.Customer, k.Project)).OrderBy(g => g.Key.Project))
            {
                var (customer, project) = group.Key;
                if (!active.TryGetValue(customer, out var activeSites)) continue;
                var key = $"{tenant:N}/{project:N}";
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.project_plan'), hashtext({key}))", ct);
                var row = await Projects(scope, customer)
                    .SingleOrDefaultAsync(p => p.Id == project && p.CompanyId == company, ct);
                if (row is null) continue;
                var state = await LoadFile(tenant, Entry(row), ct);
                var sites = group.Select(k => k.Site).Distinct().Where(id =>
                    state.Sites.TryGetValue(id, out var site) && site.Visible(scope) &&
                    Permitted(site, scope.ActorId, scope.MembershipId)).ToArray();
                var available = (await activeSites(sites)).ToHashSet();
                foreach (var task in Activities(state, available).Where(t => t.Open &&
                    group.Any(k => k.Task == t.TaskId && k.Site == t.SiteId)))
                {
                    var entry = new AssignedOrderTask(task.TaskId, task.PackageId, task.OrderId,
                        task.OrderNumber, task.SiteId);
                    result.Add(new(scope.TenantId, row.CompanyId, scope.ActorId, scope.MembershipId,
                        customer, project, state.Revision, new(entry,
                            state.Tasks[task.TaskId].Responsible.UserId == scope.ActorId)));
                }
            }
            return await read(result.ToArray());
        }, ct, currentPlan: true);
    }
}
