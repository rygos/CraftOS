using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IWorkWarningStaff
{
    // The applicant's own read and the HR review use different authorizations. A team alone
    // never establishes a branch. Test uniqueness before restricting peers to this branch.
    private Task<T> WarningScope<T>(Guid tenant, Guid company, Guid reviewer, Guid? target,
        Func<WarningEmployee[], Task<T>> action, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "personnel.read",
            actor => !actor.Owner && actor.Can("timetracking.self.read") && actor.Can("timetracking.warnings.read")
                && actor.Companies.Any(c => c.Id == company), async actor =>
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                var people = Current(tenant, company).Where(r => r.Active && r.MembershipId != null);
                var self = await people.Where(r => r.MembershipId == actor.MembershipId)
                    .Select(r => new { r.EmployeeId, r.BranchId, r.TeamId }).Take(2).ToArrayAsync(ct);
                if (self.Length != 1 || self[0].EmployeeId != reviewer ||
                    self[0].BranchId is not Guid branch || branch == Guid.Empty) throw Forbidden();
                var workplace = await units.Read(tenant, company, false, ct);
                bool InBranch(Guid? team) => team is null ||
                    workplace.Teams.Any(t => t.Id == team && (t.BranchId is null || t.BranchId == branch));
                if (!workplace.Branches.Any(b => b.Id == branch) || !InBranch(self[0].TeamId)) throw Forbidden();

                var peers = people.Where(r => r.BranchId == branch && r.EmployeeId != reviewer &&
                    r.MembershipId != actor.MembershipId && !people.Any(other =>
                        other.MembershipId == r.MembershipId && other.EmployeeId != r.EmployeeId));
                if (target.HasValue) peers = peers.Where(r => r.EmployeeId == target.Value);
                var rows = await peers.OrderBy(r => r.EmployeeId)
                    .Select(r => new { r.EmployeeId, r.MembershipId, r.TeamId }).ToArrayAsync(ct);
                return await action(rows.Where(r => InBranch(r.TeamId))
                    .Select(r => new WarningEmployee(r.EmployeeId, r.MembershipId!.Value, branch)).ToArray());
            }, ct);

    Task<WarningEmployee[]> IWorkWarningStaff.Peers(Guid tenant, Guid company, Guid reviewer, CancellationToken ct) =>
        WarningScope(tenant, company, reviewer, null, Task.FromResult, ct);

    Task<AssignedWorkModel[]> IWorkWarningStaff.ForDay(Guid tenant, Guid company, Guid reviewer,
        WarningEmployee subject, DateOnly day, DateOnly first, DateOnly last, CancellationToken ct) =>
        WarningScope(tenant, company, reviewer, subject.EmployeeId, async peers =>
        {
            if (first > day || last < day || peers.Length != 1 || peers[0] != subject) throw Missing();
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.employee_id', {subject.EmployeeId.ToString()}, true),
                       set_config('craftos.reviewer_id', {reviewer.ToString()}, true),
                       set_config('craftos.subject_membership_id', {subject.MembershipId.ToString()}, true),
                       set_config('craftos.branch_id', {subject.BranchId.ToString()}, true),
                       set_config('craftos.operation', 'personnel.workmodel.warning', true)
                """, ct);
            return await WorkModelSelection.Overlapping(db.Set<WorkAssignment>().AsNoTracking(),
                ModelRows(tenant, company), tenant, company, subject.EmployeeId, day, first, last).ToArrayAsync(ct);
        }, ct);
}
