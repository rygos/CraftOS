using System.Data;
using System.Security.Cryptography;
using System.Text;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IOwnWorkplace, IOwnAttendanceWorkplace
{
    Task<T> IOwnWorkplace.WithOwnWorkplace<T>(Guid tenant, Guid company, Func<Task<T>> read, CancellationToken ct) =>
        WithWorkplace(tenant, company, (_, _, _) => read(), ct);

    Task<T> IOwnWorkplace.WithOwnWorkplaceStamp<T>(Guid tenant, Guid company, Func<string, DateTime, Task<T>> read, CancellationToken ct) =>
        WithWorkplace(tenant, company, (_, stamp, changedAt) => read(stamp, changedAt), ct);

    Task<T> IOwnAttendanceWorkplace.WithOwnAttendanceWorkplace<T>(Guid tenant, Guid company, Func<Guid, string, Task<T>> read, CancellationToken ct) =>
        WithWorkplace(tenant, company, (employee, stamp, _) => read(employee, stamp), ct, requireOwnTime: true);

    private Task<T> WithWorkplace<T>(Guid tenant, Guid company, Func<Guid, string, DateTime, Task<T>> read, CancellationToken ct, bool requireOwnTime = false) =>
        db.RunScoped(gate, tenant, "personnel.read",
            actor => actor.Can("scheduling.personal.read") && actor.Companies.Any(c => c.Id == company) &&
                (!requireOwnTime || actor.Can("timetracking.self.read") && actor.Can("timetracking.self.write")),
            async actor =>
            {
                var key = $"{tenant:N}/{company:N}";
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.company_id', {company.ToString()}, true),
                           pg_advisory_xact_lock_shared(hashtext('craftos.personnel'), hashtext({key}))
                    """, ct);
                // Resolve after acquiring the same lock used by employee changes. Never load a roster.
                var matches = await Current(tenant, company).Where(r => r.Active && r.MembershipId == actor.MembershipId)
                    .Select(r => new { r.EmployeeId, r.Revision, r.BranchId, r.TeamId, r.OccurredAt }).Take(2).ToArrayAsync(ct);
                if (!ValidWorkplace(matches.Select(r => new PersonalWorkplace(r.BranchId, r.TeamId)).ToArray(), await units.Read(tenant, company, false, ct)))
                    throw ModuleException.Forbidden();
                var person = matches[0];
                var material = FormattableString.Invariant($"CraftOS workplace v1/{tenant:D}/{company:D}/{actor.MembershipId:D}/{person.EmployeeId:D}/{person.BranchId:D}/{person.Revision}");
                return await read(person.EmployeeId, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material))), person.OccurredAt);
            }, ct, IsolationLevel.ReadCommitted);

    internal sealed record PersonalWorkplace(Guid? BranchId, Guid? TeamId);

    internal static bool ValidWorkplace(PersonalWorkplace[] matches, Workplace workplace) =>
        matches is [{ BranchId: Guid branch, TeamId: var team }] && branch != Guid.Empty &&
        workplace.Branches.Any(b => b.Id == branch) && (team == null ||
            workplace.Teams.Any(t => t.Id == team && (t.BranchId == null || t.BranchId == branch)));
}
