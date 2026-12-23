using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

internal sealed record VersionedShift(RecordedShift Original, RecordedShift Effective, long Version, Guid? CorrectionId = null)
{
    internal WarningShift Reference => new(Effective.Key, Version, CorrectionId);
}

internal sealed class ShiftWindow
{
    public Guid Id { get; init; }
    public long StartUtcTicks { get; init; }
    public long EndUtcTicks { get; init; }
}

public sealed partial class TimeTrackingDbContext
{
    internal Task LockPerson(Guid tenant, Guid company, Guid employee, CancellationToken ct, bool shared = false)
    {
        var key = $"{tenant:N}/{company:N}/{employee:N}";
        return shared
            ? Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.time_tracking'), hashtext({key}))", ct)
            : Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtext('craftos.time_tracking'), hashtext({key}))", ct);
    }

    internal IQueryable<CorrectionWithdrawal> CorrectionWithdrawals(Guid tenant, Guid company) =>
        Set<CorrectionWithdrawal>().AsNoTracking().Where(w => w.TenantId == tenant && w.CompanyId == company);

    internal IQueryable<Correction> Pending(Guid tenant, Guid company) =>
        Set<Correction>().AsNoTracking().Where(c => c.TenantId == tenant && c.CompanyId == company &&
            !Set<CorrectionDecision>().Any(d => d.TenantId == tenant && d.CompanyId == company && d.CorrectionId == c.Id) &&
            !Set<CorrectionWithdrawal>().Any(w => w.TenantId == tenant && w.CompanyId == company && w.CorrectionId == c.Id));

    // Within the same person lock and transaction as the new recording or allocation.
    // Only the last work end moves. A new shift can therefore collide solely with a
    // pending extension. Every later allocation on the sheet requires a fresh review.
    internal async Task Invalidate(TimesheetKey key, RecordedShift? recording, CancellationToken ct)
    {
        await Database.ExecuteSqlRawAsync("SELECT set_config('craftos.operation', 'time_tracking.invalidate', true)", ct);
        var (tenant, company, employee, sheet) = key;
        var open = Pending(tenant, company).Where(c => c.EmployeeId == employee);
        open = recording is null ? open.Where(c => c.TimesheetId == sheet) :
            open.Where(c => c.WorkStartUtcTicks < recording.End.UtcTicks && recording.Start.UtcTicks < c.ProposedEndUtcTicks);
        var ids = await open.Where(c => !Set<CorrectionConflict>().Any(f => f.TenantId == tenant &&
            f.CompanyId == company && f.CorrectionId == c.Id)).Select(c => c.Id).ToArrayAsync(ct);
        if (ids.Length == 0) return;
        AddRange(ids.Select(id => new CorrectionConflict(tenant, company, id)));
        await SaveChangesAsync(ct);
    }

    private IQueryable<Correction> Approved(Guid tenant, Guid company, Guid employee) =>
        from c in Set<Correction>().AsNoTracking()
        join d in Set<CorrectionDecision>().AsNoTracking() on new { c.TenantId, c.CompanyId, c.Id }
            equals new { d.TenantId, d.CompanyId, Id = d.CorrectionId }
        where c.TenantId == tenant && c.CompanyId == company && c.EmployeeId == employee && d.Approved
        select c;

    internal IQueryable<ShiftWindow> Windows(Guid tenant, Guid company, Guid employee)
    {
        var approved = Approved(tenant, company, employee);
        return Set<Timesheet>().AsNoTracking()
            .Where(s => s.TenantId == tenant && s.CompanyId == company && s.EmployeeId == employee)
            .Select(s => new ShiftWindow
            {
                Id = s.Id,
                StartUtcTicks = s.StartUtcTicks,
                EndUtcTicks = approved.Where(c => c.TimesheetId == s.Id).OrderByDescending(c => c.BaseVersion)
                    .Select(c => (long?)c.ShiftEndUtcTicks).FirstOrDefault() ?? s.EndUtcTicks
            });
    }

    // Only the immediately preceding effective boundary is relevant. Do not load prior work or reasons.
    internal async Task<PreviousEnd?> PreviousShiftEnd(Guid tenant, Guid company, Guid employee, long before,
        CancellationToken ct)
    {
        var approved = Approved(tenant, company, employee);
        var previous = await Windows(tenant, company, employee).Where(s => s.EndUtcTicks <= before)
            .OrderByDescending(s => s.EndUtcTicks).ThenBy(s => s.Id)
            .Select(s => new
            {
                s.Id, s.EndUtcTicks,
                Correction = approved.Where(c => c.TimesheetId == s.Id).OrderByDescending(c => c.BaseVersion)
                    .Select(c => new { c.Id, c.BaseVersion }).FirstOrDefault()
            }).FirstOrDefaultAsync(ct);
        if (previous is null) return null;
        var key = new TimesheetKey(tenant, company, employee, previous.Id);
        return new(new(key, previous.Correction?.BaseVersion + 1 ?? 0, previous.Correction?.Id),
            new DateTimeOffset(previous.EndUtcTicks, TimeSpan.Zero));
    }

    internal async Task<VersionedShift> CurrentShift(TimesheetKey key, CancellationToken ct)
    {
        var original = await ReadAsync(key, ct) ?? throw Missing();
        var latest = await Approved(key.TenantId, key.CompanyId, key.EmployeeId)
            .Where(c => c.TimesheetId == key.Id).OrderByDescending(c => c.BaseVersion)
            .Select(c => new { c.Id, c.BaseVersion, c.ProposedEndUtcTicks }).FirstOrDefaultAsync(ct);
        return latest is null ? new(original, original, 0) :
            new(original, CorrectionRules.Apply(original, latest.ProposedEndUtcTicks), latest.BaseVersion + 1, latest.Id);
    }
}
