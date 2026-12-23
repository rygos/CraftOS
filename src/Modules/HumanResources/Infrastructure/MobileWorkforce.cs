using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IMobileWorkforce
{
    Task<MobileWorker> IMobileWorkforce.Own(Guid tenant, Guid company, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "personnel.read", a => a.Companies.Any(c => c.Id == company) &&
            a.Can("scheduling.personal.read") && a.Can("scheduling.mobile.read"), async actor =>
        {
            var workplace = await MobileWorkplace(tenant, company, ct);
            return await Worker(tenant, company, actor.MembershipId, workplace, ct) ?? throw Forbidden();
        }, ct);

    Task<MobileWorker?> IMobileWorkforce.ForDispatch(Guid tenant, Guid company, Guid branch,
        Guid? employee, Guid? lead, Guid? team, CancellationToken ct) =>
        db.RunScoped<MobileWorker?>(gate, tenant, "personnel.read", a => a.Companies.Any(c => c.Id == company) &&
            a.Can("scheduling.mobile.assign") && a.Can("scheduling.dispatch.read") &&
            a.Can("scheduling.dispatch.edit") && a.Can("scheduling.resources.read") &&
            a.Can("scheduling.resources.book"), async actor =>
        {
            var workplace = await MobileWorkplace(tenant, company, ct);
            if (!workplace.Branches.Any(b => b.Id == branch) || !actor.Can("scheduling.dispatch.central") &&
                (await Worker(tenant, company, actor.MembershipId, workplace, ct))?.BranchId != branch)
                throw Forbidden();
            // Withdrawal needs branch authority even when the previous employee has left.
            if (employee is null) return null;
            // A local dispatcher must still be able to see the lead of a team booking.
            if (lead is null || lead != employee && (!team.HasValue || !await Current(tenant, company)
                .AnyAsync(r => r.EmployeeId == lead && r.Active && r.BranchId == branch && r.TeamId == team, ct)))
                throw Missing();
            var membership = await Current(tenant, company)
                .Where(r => r.EmployeeId == employee && r.Active && r.BranchId == branch)
                .Select(r => r.MembershipId).SingleOrDefaultAsync(ct) ?? throw Missing();
            var worker = await Worker(tenant, company, membership, workplace, ct);
            return worker?.EmployeeId == employee ? worker : throw Missing();
        }, ct);

    private async Task<Workplace> MobileWorkplace(Guid tenant, Guid company, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync(
            $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
        return await units.Read(tenant, company, false, ct);
    }

    private async Task<MobileWorker?> Worker(Guid tenant, Guid company, Guid membership,
        Workplace workplace, CancellationToken ct)
    {
        if (membership == Guid.Empty) return null;
        var rows = await Current(tenant, company).Where(r => r.Active && r.MembershipId == membership)
            .Select(r => new { r.EmployeeId, r.Revision, r.BranchId, r.TeamId }).Take(2).ToArrayAsync(ct);
        if (rows is not [{ BranchId: Guid branch } row] ||
            !ValidWorkplace([new(branch, row.TeamId)], workplace)) return null;
        // A team without a proven branch cannot qualify a team booking.
        var team = workplace.Teams.Any(t => t.Id == row.TeamId && t.BranchId == branch) ? row.TeamId : null;
        return new(row.EmployeeId, row.Revision, membership, branch, team);
    }
}
