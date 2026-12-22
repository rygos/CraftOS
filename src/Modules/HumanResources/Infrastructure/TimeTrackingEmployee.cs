using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IOwnTimeEmployee
{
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
