using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IOwnTimeEmployee, ICorrectionEmployee
{
    Task<Guid?> ICorrectionEmployee.CurrentBranch(Guid tenant, Guid company, Guid employee, Guid membership,
        CancellationToken ct) =>
        db.RunScoped<Guid?>(gate, tenant, "personnel.read",
            actor => actor.Can("timetracking.self.read") && actor.Companies.Any(c => c.Id == company) &&
                (actor.Can("timetracking.corrections.read") || actor.Can("timetracking.periods.read") ||
                    actor.MembershipId == membership &&
                    (actor.Can("timetracking.self.correct") || actor.Can("timetracking.self.submit"))),
            async _ =>
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                var matches = await Current(tenant, company).Where(r => r.Active && r.MembershipId == membership)
                    .Select(r => new { r.EmployeeId, r.BranchId, r.TeamId }).Take(2).ToArrayAsync(ct);
                if (matches.Length != 1 || matches[0].EmployeeId != employee ||
                    matches[0].BranchId is not Guid branch || branch == Guid.Empty) return null;

                // A team may have moved to another department after the last employee revision.
                var workplace = await units.Read(tenant, company, false, ct);
                if (!workplace.Branches.Any(b => b.Id == branch) ||
                    matches[0].TeamId is Guid team && !workplace.Teams.Any(t =>
                        t.Id == team && (t.BranchId == null || t.BranchId == branch))) return null;
                return branch;
            }, ct);

    Task<Guid?> IOwnTimeEmployee.Resolve(Guid tenant, Guid company, CancellationToken ct) =>
        db.RunScoped<Guid?>(gate, tenant, "personnel.read",
            actor => actor.Can("timetracking.self.read") && actor.Companies.Any(c => c.Id == company),
            async actor =>
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                // Filter only the latest revisions. An old assignment must not survive a transfer.
                var matches = await Current(tenant, company)
                    .Where(r => r.Active && r.MembershipId == actor.MembershipId)
                    .Select(r => r.EmployeeId).Take(2).ToArrayAsync(ct);
                return matches.Length == 1 ? matches[0] : null;
            }, ct);
}
