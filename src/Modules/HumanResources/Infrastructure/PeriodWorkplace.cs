using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IPeriodWorkplace
{
    Task<Guid?> IPeriodWorkplace.RecipientBranch(Guid tenant, Guid company, CancellationToken ct) =>
        PeriodBranch(tenant, company, null, null, ct);

    async Task<bool> IPeriodWorkplace.PayrollEmployee(Guid tenant, Guid company, Guid branch, Guid employee,
        CancellationToken ct) =>
        branch != Guid.Empty && employee != Guid.Empty &&
        await PeriodBranch(tenant, company, employee, null, ct) == branch;

    async Task<bool> IPeriodWorkplace.Matches(Guid tenant, Guid company, Guid branch, Guid employee, Guid membership,
        CancellationToken ct) =>
        branch != Guid.Empty && employee != Guid.Empty && membership != Guid.Empty &&
        await PeriodBranch(tenant, company, employee, membership, ct) == branch;

    private Task<Guid?> PeriodBranch(Guid tenant, Guid company, Guid? employee, Guid? membership, CancellationToken ct) =>
        db.RunScoped<Guid?>(gate, tenant, "personnel.read", actor =>
            actor.Companies.Any(c => c.Id == company) && (actor.Can("payroll.periods.receive") ||
            actor.Can("projects.periods.receive") && actor.Can("projects.time.read") &&
            actor.Can("projects.directory.read") && actor.Can("projects.orders.read") &&
            actor.Can("crm.customers.read") && actor.Can("crm.properties.read")), async actor =>
            {
                var member = membership ?? actor.MembershipId;
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                var active = Current(tenant, company).Where(r => r.Active && r.MembershipId != null);
                if (employee is Guid person && membership is null)
                {
                    if (!actor.Can("payroll.periods.receive")) return null;
                    active = active.Where(r => r.EmployeeId == person);
                }
                else active = active.Where(r => r.MembershipId == member);
                var matches = await active.Select(r => new { r.EmployeeId, r.BranchId, r.TeamId }).Take(2).ToArrayAsync(ct);
                if (matches.Length != 1 || employee is Guid id && matches[0].EmployeeId != id ||
                    matches[0].BranchId is not Guid branch || branch == Guid.Empty) return null;
                var workplace = await units.Read(tenant, company, false, ct);
                if (!workplace.Branches.Any(b => b.Id == branch) ||
                    matches[0].TeamId is Guid team && !workplace.Teams.Any(t =>
                        t.Id == team && (t.BranchId == null || t.BranchId == branch))) return null;
                return branch;
            }, ct);
}
