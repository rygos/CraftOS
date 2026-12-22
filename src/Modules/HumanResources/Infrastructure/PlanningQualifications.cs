using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IPlanningQualifications
{
    public Task<QualificationLabel[]> Choices(Guid tenant, Guid company, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "personnel.qualification.select",
            actor => actor.Companies.Any(c => c.Id == company) && actor.Can("scheduling.dispatch.read") &&
                actor.Can("scheduling.resources.read") && actor.Can("scheduling.qualifications.select"),
            async _ =>
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                return await Kinds(tenant).Where(k => k.Active).OrderBy(k => k.Name).ThenBy(k => k.Id)
                    .Select(k => new QualificationLabel(k.Id, k.Name)).ToArrayAsync(ct);
            }, ct);

    public async Task<bool> Covers(Guid tenant, Guid company, Guid employeeId, Guid qualificationId,
        DateTimeOffset start, DateTimeOffset endExclusive, CancellationToken ct) =>
        (await Check(tenant, company, [new(employeeId, qualificationId, start, endExclusive)], ct))[0];

    public Task<bool[]> Check(Guid tenant, Guid company, QualificationCheck[] checks, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "personnel.read",
            actor => actor.Companies.Any(c => c.Id == company) && actor.Can("scheduling.dispatch.read") &&
                actor.Can("scheduling.resources.read"),
            async actor =>
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                var local = actor.Can("scheduling.dispatch.central") ? null : await LocalBranch(tenant, company, actor, ct);
                var requested = checks.Select(c => c.EmployeeId).Distinct().ToArray();
                var visible = await VisiblePeople(tenant, company, actor, local)
                    .Where(r => r.Active && requested.Contains(r.EmployeeId)).Select(r => r.EmployeeId).ToHashSetAsync(ct);

                // One consistent HR snapshot, with a separate RLS scope for each visible lead and type.
                var result = new bool[checks.Length];
                foreach (var group in checks.Select((check, index) => (check, index))
                    .Where(x => visible.Contains(x.check.EmployeeId) && x.check.QualificationId != Guid.Empty &&
                        x.check.Start < x.check.EndExclusive)
                    .GroupBy(x => (x.check.EmployeeId, x.check.QualificationId)))
                {
                    var (employeeId, qualificationId) = group.Key;
                    await db.Database.ExecuteSqlAsync($"""
                        SELECT set_config('craftos.operation', 'personnel.qualification.check', true),
                               set_config('craftos.employee_id', {employeeId.ToString()}, true),
                               set_config('craftos.qualification_id', {qualificationId.ToString()}, true)
                        """, ct);
                    var from = group.Min(x => x.check.Start).ToUniversalTime();
                    var until = group.Max(x => x.check.EndExclusive).ToUniversalTime();
                    var windows = await db.Set<EmployeeQualification>().AsNoTracking()
                        .Where(q => q.TenantId == tenant && q.CompanyId == company && q.EmployeeId == employeeId &&
                            q.QualificationId == qualificationId && q.ValidFrom < until && q.ValidUntilExclusive > from)
                        .Select(q => new QualificationWindow(q.QualificationId, q.ValidFrom, q.ValidUntilExclusive))
                        .ToListAsync(ct);
                    // Resolve the latest revision before filtering by dates or revocation.
                    var managed = await LatestAssignments(tenant, company, employeeId)
                        .Where(a => a.QualificationId == qualificationId && !a.Revoked)
                        .Select(a => new { a.ValidFrom, a.ValidThrough }).ToArrayAsync(ct);
                    windows.AddRange(managed.Select(a => QualificationValidity.Window(qualificationId, a.ValidFrom, a.ValidThrough)));
                    foreach (var (check, index) in group)
                        result[index] = QualificationValidity.Covers(qualificationId, check.Start, check.EndExclusive, windows);
                }
                return result;
            }, ct);
}
