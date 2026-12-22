using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IPlanningQualifications
{
    public Task<bool> Covers(Guid tenant, Guid company, Guid employeeId, Guid qualificationId,
        DateTimeOffset start, DateTimeOffset endExclusive, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "personnel.read",
            actor => actor.Companies.Any(c => c.Id == company) && actor.Can("scheduling.dispatch.read") &&
                actor.Can("scheduling.resources.read"),
            async actor =>
            {
                if (employeeId == Guid.Empty || qualificationId == Guid.Empty || endExclusive <= start) return false;
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                var local = actor.Can("scheduling.dispatch.central") ? null : await LocalBranch(tenant, company, actor, ct);
                if (!await VisiblePeople(tenant, company, actor, local)
                        .AnyAsync(r => r.Active && r.EmployeeId == employeeId, ct)) return false;

                // Only this one employee and requirement are readable in this HR transaction.
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.operation', 'personnel.qualification.check', true),
                           set_config('craftos.employee_id', {employeeId.ToString()}, true),
                           set_config('craftos.qualification_id', {qualificationId.ToString()}, true)
                    """, ct);
                var from = start.ToUniversalTime();
                var until = endExclusive.ToUniversalTime();
                var windows = await db.Set<EmployeeQualification>().AsNoTracking()
                    .Where(q => q.TenantId == tenant && q.CompanyId == company && q.EmployeeId == employeeId &&
                        q.QualificationId == qualificationId && q.ValidFrom < until && q.ValidUntilExclusive > from)
                    .Select(q => new QualificationWindow(q.QualificationId, q.ValidFrom, q.ValidUntilExclusive))
                    .ToArrayAsync(ct);
                return QualificationValidity.Covers(qualificationId, from, until, windows);
            }, ct);
}
