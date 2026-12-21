using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IPlanningRoster
{
    public Task<PlanningRoster> Read(Guid tenant, Guid company, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "personnel.read",
            actor => actor.Companies.Any(c => c.Id == company) && (actor.Can("scheduling.company.read") ||
                actor.Can("scheduling.personal.read") || actor.Can("scheduling.dispatch.read")),
            async actor =>
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                var workplace = await units.Read(tenant, company, false, ct);
                var central = actor.Can("scheduling.dispatch.central");
                var local = central ? null : await Current(tenant, company)
                    .Where(r => r.Active && r.MembershipId == actor.MembershipId)
                    .Select(r => r.BranchId).SingleOrDefaultAsync(ct);
                var branches = workplace.Branches.Where(b => central || b.Id == local).ToArray();
                var teams = workplace.Teams.Where(t => central || (local.HasValue && t.BranchId == local)).ToArray();
                var all = actor.Can("scheduling.dispatch.read");
                var own = actor.Can("scheduling.personal.read");
                var people = from r in Current(tenant, company)
                             join root in db.Set<Employee>().AsNoTracking()
                                 on new { r.TenantId, r.CompanyId, Id = r.EmployeeId }
                                 equals new { root.TenantId, root.CompanyId, root.Id }
                             where (all && (central || (local.HasValue && r.BranchId == local))) ||
                                   (own && r.Active && r.MembershipId == actor.MembershipId)
                             orderby r.Name, root.Number
                             select new PlanningPerson(r.EmployeeId, r.Name, root.Number, r.Job, r.BranchId, r.TeamId,
                                 r.Active, r.MembershipId == actor.MembershipId && r.Active);
                return new PlanningRoster(await people.ToArrayAsync(ct), branches, all ? teams : []);
            }, ct);
}
