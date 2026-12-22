using System.Data;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IAbsenceDirectory
{
    internal static bool MayReadAbsences(ModuleActor actor) =>
        actor.Can("personnel.staff.read") && actor.Can("personnel.absences.read");

    internal static bool MayEditAbsences(ModuleActor actor) =>
        MayReadAbsences(actor) && actor.Can("personnel.staff.edit") && actor.Can("personnel.absences.edit");

    private Task<T> AbsenceScope<T>(Guid tenant, Guid company, Guid employee, bool write,
        Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "personnel.read",
            actor => actor.Companies.Any(c => c.Id == company) &&
                (write ? MayEditAbsences(actor) : MayReadAbsences(actor)),
            async actor =>
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                if (write)
                {
                    // Serialize with booking and personnel changes in that order.
                    var tenantKey = tenant.ToString("N");
                    var staffKey = $"{tenant:N}/{company:N}";
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.schedule'), hashtext({tenantKey}))", ct);
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.personnel'), hashtext({staffKey}))", ct);
                }
                if (!await Current(tenant, company).AnyAsync(r => r.EmployeeId == employee, ct)) throw Missing();
                var operation = write ? "personnel.absence.edit" : "personnel.absence.read";
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.employee_id', {employee.ToString()}, true),
                           set_config('craftos.operation', {operation}, true)
                    """, ct);
                return await action(actor);
            }, ct, write ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead);

    private IQueryable<AbsencePeriod> Periods(Guid tenant, Guid company) =>
        db.Set<AbsencePeriod>().AsNoTracking().Where(p => p.TenantId == tenant && p.CompanyId == company);

    // Determine the current version before any time, category or revocation filter.
    private IQueryable<AbsencePeriod> LatestPeriods(Guid tenant, Guid company)
    {
        var all = Periods(tenant, company);
        return all.Where(p => !all.Any(v =>
            v.EmployeeId == p.EmployeeId && v.Id == p.Id && v.Revision > p.Revision));
    }

    private IQueryable<AbsenceVersion> HistoryFor(IQueryable<AbsencePeriod> periods) =>
        from p in periods
        join d in db.Set<AbsenceDetail>().AsNoTracking()
            on new { p.TenantId, p.CompanyId, p.EmployeeId, p.Id, p.Revision }
            equals new { d.TenantId, d.CompanyId, d.EmployeeId, d.Id, d.Revision }
        orderby p.Id descending, p.Revision descending
        select new AbsenceVersion(p.Id, p.Revision, AbsenceRules.Local(d.Kind, d.AllDay, p.StartUtc, p.EndUtc),
            p.Revoked, d.ActorMembershipId, d.OccurredAt);

    public Task<AbsenceVersion[]> Absences(Guid tenant, Guid company, Guid employee, CancellationToken ct) =>
        AbsenceScope(tenant, company, employee, false, _ =>
            HistoryFor(Periods(tenant, company).Where(p => p.EmployeeId == employee)).ToArrayAsync(ct), ct);

    public Task<AbsenceVersion> Record(Guid tenant, Guid company, Guid employee, AbsenceInput input, CancellationToken ct) =>
        AbsenceScope(tenant, company, employee, true, actor =>
            AppendAbsence(actor, company, employee, Guid.CreateVersion7(), 1, input, false, ct), ct);

    public Task<AbsenceVersion> Correct(Guid tenant, Guid company, Guid employee, Guid id, CorrectAbsence input,
        CancellationToken ct) =>
        ChangeAbsence(tenant, company, employee, id, input.Revision, input.Details ?? throw Invalid(), ct);

    public Task<AbsenceVersion> Revoke(Guid tenant, Guid company, Guid employee, Guid id, RevokeAbsence input,
        CancellationToken ct) => ChangeAbsence(tenant, company, employee, id, input.Revision, null, ct);

    private Task<AbsenceVersion> ChangeAbsence(Guid tenant, Guid company, Guid employee, Guid id,
        long revision, AbsenceInput? correction, CancellationToken ct) =>
        AbsenceScope(tenant, company, employee, true, async actor =>
        {
            var prior = await HistoryFor(LatestPeriods(tenant, company)
                .Where(p => p.EmployeeId == employee && p.Id == id)).SingleOrDefaultAsync(ct) ?? throw Missing();
            if (prior.Revision != revision || prior.Revoked) throw Conflict();
            if (prior.Details == correction) return prior;
            return await AppendAbsence(actor, company, employee, id, revision + 1,
                correction ?? prior.Details, correction is null, ct);
        }, ct);

    private async Task<AbsenceVersion> AppendAbsence(ModuleActor actor, Guid company, Guid employee, Guid id,
        long revision, AbsenceInput input, bool revoked, CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var (start, end) = AbsenceRules.Window(input);
        if (!revoked && await LatestPeriods(tenant, company).AnyAsync(p =>
            p.EmployeeId == employee && p.Id != id && !p.Revoked && p.StartUtc == start && p.EndUtc == end &&
            db.Set<AbsenceDetail>().Any(d => d.TenantId == tenant && d.CompanyId == company &&
                d.EmployeeId == employee && d.Id == p.Id && d.Revision == p.Revision && d.Kind == input.Kind), ct))
            throw Conflict();

        var now = DateTime.UtcNow;
        db.Add(new AbsencePeriod(tenant, company, employee, id, revision, start, end, revoked));
        db.Add(new AbsenceDetail(tenant, company, employee, id, revision, input.Kind!, input.AllDay!.Value,
            actor.UserId, actor.MembershipId, now));
        await db.SaveChangesAsync(ct);
        return new(id, revision, input, revoked, actor.MembershipId, now);
    }
}
