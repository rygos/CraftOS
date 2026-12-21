namespace CraftOS.HumanResources;

internal readonly record struct EffectiveUnavailability(Guid TenantId, Guid CompanyId, Guid EmployeeId,
    DateTimeOffset Start, DateTimeOffset End);

internal readonly record struct UnavailableWindow(Guid EmployeeId, DateTimeOffset StartUtc, DateTimeOffset EndUtc);

internal static class UnavailabilityProjection
{
    internal static UnavailableWindow[] Project(Guid tenantId, Guid companyId, IEnumerable<Guid> employeeIds,
        DateTimeOffset start, DateTimeOffset end, IEnumerable<EffectiveUnavailability> intervals)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Der Mandant fehlt.", nameof(tenantId));
        if (companyId == Guid.Empty) throw new ArgumentException("Die Gesellschaft fehlt.", nameof(companyId));
        if (end <= start) throw new ArgumentException("Das Planungsfenster muss eine positive Dauer haben.", nameof(end));
        ArgumentNullException.ThrowIfNull(employeeIds);
        ArgumentNullException.ThrowIfNull(intervals);
        var selected = employeeIds.ToHashSet();
        if (selected.Contains(Guid.Empty))
            throw new ArgumentException("Die Auswahl enthält eine leere Personenkennung.", nameof(employeeIds));

        var clipped = new List<UnavailableWindow>();
        foreach (var interval in intervals)
        {
            if (interval.TenantId == Guid.Empty || interval.CompanyId == Guid.Empty || interval.EmployeeId == Guid.Empty)
                throw new ArgumentException("Mandant, Gesellschaft und Person sind erforderlich.", nameof(intervals));
            if (interval.End <= interval.Start)
                throw new ArgumentException("Jedes Intervall muss eine positive Dauer haben.", nameof(intervals));
            if (interval.TenantId != tenantId || interval.CompanyId != companyId || !selected.Contains(interval.EmployeeId))
                continue;
            if (interval.End <= start || interval.Start >= end) continue;

            var left = interval.Start < start ? start : interval.Start;
            var right = interval.End > end ? end : interval.End;
            clipped.Add(new(interval.EmployeeId, left.ToUniversalTime(), right.ToUniversalTime()));
        }

        // Half-open windows that touch have no gap. Only the last window can still grow.
        var result = new List<UnavailableWindow>();
        foreach (var window in clipped.OrderBy(w => w.EmployeeId).ThenBy(w => w.StartUtc))
        {
            if (result.Count == 0 || result[^1].EmployeeId != window.EmployeeId || result[^1].EndUtc < window.StartUtc)
                result.Add(window);
            else if (window.EndUtc > result[^1].EndUtc)
                result[^1] = result[^1] with { EndUtc = window.EndUtc };
        }
        return result.ToArray();
    }
}
