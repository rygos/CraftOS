using System.Data;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

public sealed class OwnTimesheets(TimeTrackingDbContext db, ITenantGate gate, IOwnTimeEmployee employees)
    : IOwnTimesheets
{
    internal Task<T> Scope<T>(Guid tenant, Guid company, bool write, Func<Guid, ModuleActor, Task<T>> action,
        CancellationToken ct, bool allocation = false)
    {
        if (tenant == Guid.Empty || company == Guid.Empty) throw Invalid();
        return db.RunScoped(gate, tenant, write && !allocation ? "time_tracking.record" : "time_tracking.read",
            actor => OwnTimeRules.Allowed(actor, company, write) && (!allocation || AllocationRules.Allowed(actor, write)),
            async actor =>
            {
                // HR takes the matching exclusive lock before changing the current assignment.
                // Resolve only after waiting, and keep the shared lock through our commit.
                var staff = $"{tenant:N}/{company:N}";
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.personnel'), hashtext({staff}))", ct);
                if (await employees.Resolve(tenant, company, ct) is not Guid employee || employee == Guid.Empty)
                    throw Forbidden();
                await db.Database.ExecuteSqlAsync($"""
                    SELECT pg_catalog.set_config('craftos.company_id', {company.ToString()}, true),
                           pg_catalog.set_config('craftos.employee_id', {employee.ToString()}, true)
                    """, ct);
                // All changes to one person's effective times serialize on the same lock.
                if (write) await db.LockPerson(tenant, company, employee, ct);
                return await action(employee, actor);
            }, ct, IsolationLevel.ReadCommitted);
    }

    private IQueryable<Timesheet> Own(Guid tenant, Guid company, Guid employee) =>
        db.Set<Timesheet>().AsNoTracking().Where(s =>
            s.TenantId == tenant && s.CompanyId == company && s.EmployeeId == employee);

    public Task<RecordingResult> Record(Guid tenant, Guid company, RecordOwnTime input, CancellationToken ct) =>
        Scope(tenant, company, true, async (employee, _) =>
        {
            var key = new TimesheetKey(tenant, company, employee, Guid.CreateVersion7());
            var shift = OwnTimeRules.Validate(key, input);
            var own = Own(tenant, company, employee);
            var previous = await own.Where(s => s.RequestId == input.RequestId)
                .Select(s => (Guid?)s.Id).SingleOrDefaultAsync(ct);
            if (previous is Guid id)
            {
                var saved = await db.ReadAsync(key with { Id = id }, ct) ?? throw Conflict();
                return OwnTimeRules.Repeat(saved, shift);
            }

            // Compare the whole half-open shift, including any gaps between its entries.
            if (await db.Windows(tenant, company, employee).AnyAsync(s => s.StartUtcTicks < shift.End.UtcTicks &&
                shift.Start.UtcTicks < s.EndUtcTicks, ct)) throw Conflict();
            await db.AppendAsync(shift, ct, input.RequestId);
            await db.Invalidate(key, shift, ct);
            await db.InvalidatePeriods(key, shift.Start.UtcTicks, shift.End.UtcTicks, ct);
            return new RecordingResult(OwnTimeRules.View(shift), true);
        }, ct);

    public Task<OwnTimesheet> Read(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scope(tenant, company, false, async (employee, _) =>
        {
            if (id == Guid.Empty) throw Invalid();
            var shift = await db.CurrentShift(new(tenant, company, employee, id), ct);
            return OwnTimeRules.View(shift.Effective);
        }, ct);

    public Task<OwnTimesheetPage> List(Guid tenant, Guid company, Guid? before, CancellationToken ct) =>
        Scope(tenant, company, false, async (employee, actor) =>
        {
            const int pageSize = 20;
            if (before == Guid.Empty) throw Invalid();
            var own = db.Windows(tenant, company, employee);
            if (before is Guid cursor)
            {
                var start = await own.Where(s => s.Id == cursor)
                    .Select(s => (long?)s.StartUtcTicks).SingleOrDefaultAsync(ct) ?? throw Missing();
                own = own.Where(s => s.StartUtcTicks < start ||
                    (s.StartUtcTicks == start && s.Id.CompareTo(cursor) < 0));
            }
            var rows = await own.OrderByDescending(s => s.StartUtcTicks).ThenByDescending(s => s.Id)
                .Select(s => new { s.Id, s.StartUtcTicks, s.EndUtcTicks }).Take(pageSize + 1).ToArrayAsync(ct);
            var items = rows.Take(pageSize).Select(s => new TimesheetSummary(s.Id,
                new DateTime(s.StartUtcTicks, DateTimeKind.Utc), new DateTime(s.EndUtcTicks, DateTimeKind.Utc))).ToArray();
            return new OwnTimesheetPage(items, rows.Length > pageSize ? items[^1].Id : null, OwnTimeRules.CanRecord(actor))
            {
                CanViewAllocations = AllocationRules.Allowed(actor, false),
                CanViewCorrections = CorrectionRules.Own(actor, false),
                CanReviewCorrections = CorrectionRules.Review(actor, false),
                CanEvaluateDay = OwnWorkDay.Allowed(actor),
                CanReviewWarnings = WorkWarnings.Allowed(actor, false),
                CanSubmitPeriods = PeriodRules.Own(actor),
                CanReviewPeriods = PeriodRules.Review(actor, false)
            };
        }, ct);
}
