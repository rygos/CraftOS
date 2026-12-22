using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IPlanningAvailability
{
    public Task<PlanningBlock[]> Unavailable(Guid tenant, Guid company, Guid[] employees,
        DateTimeOffset start, DateTimeOffset endExclusive, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "personnel.read",
            actor => actor.Companies.Any(c => c.Id == company) &&
                (actor.Can("scheduling.dispatch.read") || actor.Can("scheduling.personal.read")),
            async actor =>
            {
                if (start >= endExclusive) throw Invalid();
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                var local = actor.Can("scheduling.dispatch.central") ? null : await LocalBranch(tenant, company, actor, ct);
                var visible = await VisiblePeople(tenant, company, actor, local)
                    .Where(r => employees.Contains(r.EmployeeId)).Select(r => r.EmployeeId).ToArrayAsync(ct);
                if (visible.Length == 0) return Array.Empty<PlanningBlock>();
                var allowed = string.Join(",", visible);
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.operation', 'personnel.availability', true),
                           set_config('craftos.available_people', {allowed}, true)
                    """, ct);
                var periods = await LatestPeriods(tenant, company)
                    .Where(p => visible.Contains(p.EmployeeId) && !p.Revoked && p.StartUtc < endExclusive && start < p.EndUtc)
                    .Select(p => new EffectiveUnavailability(p.TenantId, p.CompanyId, p.EmployeeId, p.StartUtc, p.EndUtc))
                    .ToArrayAsync(ct);
                return UnavailabilityProjection.Project(tenant, company, visible, start, endExclusive, periods)
                    .Select(p => new PlanningBlock(p.EmployeeId, p.StartUtc, p.EndUtc)).ToArray();
            }, ct);
}
