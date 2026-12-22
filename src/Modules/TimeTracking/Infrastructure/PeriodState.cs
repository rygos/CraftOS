using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

public sealed partial class TimeTrackingDbContext
{
    internal IQueryable<PeriodSubmission> Periods(Guid tenant, Guid company) =>
        Set<PeriodSubmission>().AsNoTracking().Where(p => p.TenantId == tenant && p.CompanyId == company);

    internal IQueryable<PeriodWithdrawal> Withdrawals(Guid tenant, Guid company) =>
        Set<PeriodWithdrawal>().AsNoTracking().Where(w => w.TenantId == tenant && w.CompanyId == company);

    internal IQueryable<PeriodSubmission> OpenPeriods(Guid tenant, Guid company) =>
        Periods(tenant, company).Where(p => !Set<PeriodDecision>().Any(d =>
            d.TenantId == tenant && d.CompanyId == company && d.PeriodId == p.Id) &&
            !Set<PeriodWithdrawal>().Any(w => w.TenantId == tenant && w.CompanyId == company && w.PeriodId == p.Id));

    internal IQueryable<PeriodConflict> PeriodConflicts(Guid tenant, Guid company) =>
        Set<PeriodConflict>().AsNoTracking().Where(f => f.TenantId == tenant && f.CompanyId == company);

    // Recording, allocation and correction requests hold the same exclusive person lock
    // as submission and decision. Mark only affected pending months in that transaction.
    // Reviewers can verify freshness without SELECT on another person's source records.
    internal async Task InvalidatePeriods(TimesheetKey key, long start, long end, CancellationToken ct)
    {
        var (tenant, company, employee, _) = key;
        await Database.ExecuteSqlRawAsync(
            "SELECT set_config('craftos.operation', 'time_tracking.period_invalidate', true)", ct);
        var conflicts = PeriodConflicts(tenant, company);
        var ids = await OpenPeriods(tenant, company).Where(p => p.EmployeeId == employee &&
            p.StartUtcTicks < end && p.EndUtcTicks > start && !conflicts.Any(f => f.PeriodId == p.Id))
            .Select(p => p.Id).ToArrayAsync(ct);
        if (ids.Length == 0) return;
        AddRange(ids.Select(id => new PeriodConflict(tenant, company, id)));
        await SaveChangesAsync(ct);
    }

    internal async Task<(MonthSnapshot Snapshot, bool Pending)> MonthSources(Guid tenant, Guid company, Guid employee,
        PeriodRange range, CancellationToken ct)
    {
        await Database.ExecuteSqlRawAsync("SELECT set_config('craftos.operation', 'time_tracking.read', true)", ct);
        var windows = Windows(tenant, company, employee);
        // Both versions start at the same instant. An extension may reach a month in
        // which the effective shift has no rows, so do not pre-filter the join by end.
        var pending = await (from c in Pending(tenant, company)
                             join s in windows on c.TimesheetId equals s.Id
                             where c.EmployeeId == employee && s.StartUtcTicks < range.End &&
                                (s.EndUtcTicks > range.Start || c.ShiftEndUtcTicks > range.Start)
                             select c.Id).AnyAsync(ct);
        var ids = await windows.Where(s => s.StartUtcTicks < range.End && s.EndUtcTicks > range.Start)
            .OrderBy(s => s.StartUtcTicks).Select(s => s.Id).ToArrayAsync(ct);
        var shifts = new List<PeriodShift>(ids.Length);
        foreach (var id in ids)
        {
            var state = await CurrentShift(new(tenant, company, employee, id), ct);
            // Use the existing one-sheet scope, including assignments no longer visible
            // in the project UI. Only the immutable reference and exact bounds are needed.
            await Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.timesheet_id', {id.ToString()}, true),
                       set_config('craftos.operation', 'time_tracking.allocations', true)
                """, ct);
            var spans = await Set<Allocation>().AsNoTracking().Where(a =>
                a.TenantId == tenant && a.CompanyId == company && a.EmployeeId == employee && a.TimesheetId == id &&
                a.StartUtcTicks < range.End && a.EndUtcTicks > range.Start)
                .Select(a => new PeriodAllocation(a.Id, a.StartUtcTicks, a.EndUtcTicks)).ToArrayAsync(ct);
            shifts.Add(PeriodRules.Clip(range, state, spans));
            await Database.ExecuteSqlRawAsync("SELECT set_config('craftos.operation', 'time_tracking.read', true)", ct);
        }
        return (PeriodRules.Snapshot(shifts), pending);
    }
}
