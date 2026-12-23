using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

public sealed partial class TimeTrackingDbContext
{
    // Current own-person scope only, caller holds the exclusive person lock.
    // This query sees no mobile receipt fields or device identity.
    internal async Task<bool> MobileConflictReserved(Guid tenant, Guid company, Guid employee, Guid operation, CancellationToken ct)
    {
        // The claim policy will permit only this exact UUID, not enumeration
        // of a person's internal mobile operation history.
        await Database.ExecuteSqlAsync($"SELECT pg_catalog.set_config('craftos.mobile_operation', {operation.ToString()}, true)", ct);
        return await Set<MobileAttendanceConflictClaim>().AsNoTracking().AnyAsync(c => c.TenantId == tenant &&
            c.CompanyId == company && c.EmployeeId == employee && c.OperationId == operation, ct);
    }

    // Shared own-time writer; both callers already hold the same person lock
    // and current own-time write authority in the outer transaction.
    internal async Task<bool> TryAppendOwnShift(RecordedShift shift, Guid request, CancellationToken ct)
    {
        var (tenant, company, employee, _) = shift.Key;
        // Compare the whole half-open shift, including gaps between entries.
        if (await Windows(tenant, company, employee).AnyAsync(s => s.StartUtcTicks < shift.End.UtcTicks &&
            shift.Start.UtcTicks < s.EndUtcTicks, ct)) return false;
        await AppendAsync(shift, ct, request);
        await Invalidate(shift.Key, shift, ct);
        await InvalidatePeriods(shift.Key, shift.Start.UtcTicks, shift.End.UtcTicks, ct);
        return true;
    }
}
