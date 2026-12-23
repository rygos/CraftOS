using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

public sealed partial class TimeTrackingDbContext
{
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
