using CraftOS.Context;
using CraftOS.Scheduling.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class AppointmentCalendar
{
    private static bool MayPlan(ModuleActor actor) =>
        actor.Can("scheduling.dispatch.read") && actor.Can("scheduling.resources.read");

    private static ResourceAccess? ResourcePermissions(ModuleActor actor) => MayPlan(actor)
        ? new(Rights(actor).Companies, actor.Can("scheduling.dispatch.edit") && actor.Can("scheduling.resources.book"),
            actor.Can("scheduling.resources.manage")) : null;

    public Task<ResourceAccess> ResourceRights(Guid tenant, CancellationToken ct) =>
        gate.WithActor(tenant, actor => Task.FromResult(ResourcePermissions(actor) ?? throw Forbidden()), ct);

    private async Task<Dictionary<Guid, ResourcePool>> Catalog(CalendarScope scope, CancellationToken ct)
    {
        if (scope.Resources is not { } access) throw Forbidden();
        var owners = access.Companies.Select(c => c.Id).ToArray();
        var authorized = string.Join(",", owners);
        await db.Database.ExecuteSqlAsync(
            $"SELECT set_config('craftos.resource_firms', {authorized}, true)", ct);
        var all = db.Set<ResourcePool>().AsNoTracking()
            .Where(p => p.TenantId == scope.Tenant && owners.Contains(p.CompanyId));
        return await all.Where(r => !all.Any(v => v.Id == r.Id && v.Revision > r.Revision) &&
                (r.CompanyId == scope.Company || r.SharedWith.Contains(scope.Company)))
            .OrderBy(r => r.Name).ThenBy(r => r.Id).ToDictionaryAsync(r => r.Id, ct);
    }

    private static Guid[] Grants(CalendarScope scope, Guid[]? shared)
    {
        if (scope.Resources is not { CanManage: true } access) throw Forbidden();
        if (shared is null || shared.Length > 100 || shared.Length != shared.Distinct().Count() ||
            shared.Contains(scope.Company)) throw Invalid();
        if (shared.Any(id => !access.Companies.Any(c => c.Id == id))) throw Forbidden();
        return shared.Order().ToArray();
    }

    public Task<ResourceReceipt> Register(Guid tenant, Guid company, NewResource input, CancellationToken ct) =>
        Scope(tenant, company, true, async scope =>
        {
            var shared = Grants(scope, input.SharedWith);
            if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 80 || input.Name.Any(char.IsControl) ||
                input.Kind is not ("vehicle" or "tool" or "other") || input.Capacity is < 1 or > 999 ||
                input.Kind == "vehicle" && input.Capacity != 1) throw Invalid();
            var name = input.Name.Trim();
            var resources = await Catalog(scope, ct);
            if (resources.Values.Any(r => r.CompanyId == company &&
                string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))) throw Conflict();
            var row = new ResourcePool(tenant, company, Guid.CreateVersion7(), 1, name, input.Kind,
                input.Capacity, shared, scope.User, DateTime.UtcNow);
            db.Add(row);
            await db.SaveChangesAsync(ct);
            return new ResourceReceipt(row.Id, row.Revision);
        }, ct);

    public Task<ResourceReceipt> Share(Guid tenant, Guid company, Guid id, ShareResource input, CancellationToken ct) =>
        Scope(tenant, company, true, async scope =>
        {
            var shared = Grants(scope, input.SharedWith);
            var catalog = await Catalog(scope, ct);
            if (!catalog.TryGetValue(id, out var item) || item.CompanyId != company) throw Missing();
            if (item.Revision != input.Revision) throw Conflict();
            var unseen = item.SharedWith.Where(target => !scope.Access.Companies.Any(c => c.Id == target));
            var revised = unseen.Concat(shared).Order().ToArray();
            if (revised.Length > 100) throw Invalid();
            if (!item.SharedWith.SequenceEqual(revised))
            {
                item = item with { Revision = item.Revision + 1, SharedWith = revised,
                    ActorId = scope.User, OccurredAt = DateTime.UtcNow };
                db.Add(item);
                await db.SaveChangesAsync(ct);
            }
            return new ResourceReceipt(item.Id, item.Revision);
        }, ct);

    public Task<Guid> Report(Guid tenant, Guid company, WeatherSample input, CancellationToken ct) =>
        Scope(tenant, company, true, async scope =>
        {
            if (scope.Resources?.CanManage != true) throw Forbidden();
            var now = DateTime.UtcNow;
            if (!scope.Roster.Branches.Any(b => b.Id == input.BranchId) ||
                input.IssuedUtc.Kind != DateTimeKind.Utc || input.IssuedUtc > now ||
                input.IssuedUtc < now.AddDays(-7) || input.Wind is < 0 or > 300 ||
                input.Temperature is < -80 or > 70) throw Invalid();
            var (start, end) = ResourceRules.Bounds(input.Window);
            var id = Guid.CreateVersion7();
            db.Add(new WeatherReport(tenant, company, id, input.BranchId, start, end, input.IssuedUtc,
                input.Rain, input.Wind, input.Temperature, scope.User, now));
            await db.SaveChangesAsync(ct);
            return id;
        }, ct);
}
