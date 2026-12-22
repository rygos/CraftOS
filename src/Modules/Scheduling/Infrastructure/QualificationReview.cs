using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Scheduling.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class AppointmentCalendar
{
    private async Task<CalendarLabel[]> Choices(CalendarScope scope, CancellationToken ct)
    {
        if (!scope.CanSelectQualification) throw Forbidden();
        return scope.Choices ??= (await qualifications.Choices(scope.Tenant, scope.Company, ct))
            .Select(k => new CalendarLabel(k.Id, k.Name)).ToArray();
    }

    // A read projection, never a calendar revision. Restored coverage clears the flag on the next read.
    private async Task<HashSet<Guid>> Review(CalendarScope scope, Occupied[] rows, CancellationToken ct)
    {
        if (!scope.CanSelectQualification) return [];
        var now = DateTime.UtcNow;
        var checks = new List<QualificationCheck>();
        var ids = new List<Guid>();
        foreach (var (row, booking) in rows)
        {
            if (booking is null || row.Cancelled || row.StartUtc < now || !scope.CanRead(row) || scope.Hidden(row) ||
                row.EmployeeId is not Guid lead || Details(booking).Requirements.RequiredQualificationId is not Guid kind)
                continue;
            checks.Add(new(lead, kind, row.StartUtc, row.EndUtc));
            ids.Add(row.Id);
        }
        if (checks.Count == 0) return [];
        var covered = await qualifications.Check(scope.Tenant, scope.Company, [.. checks], ct);
        return ids.Where((_, i) => !covered[i]).ToHashSet();
    }
}
