namespace CraftOS.TimeTracking;

internal readonly record struct TimesheetKey(Guid TenantId, Guid CompanyId, Guid EmployeeId, Guid Id)
{
    internal void Validate()
    {
        if (TenantId == Guid.Empty || CompanyId == Guid.Empty || EmployeeId == Guid.Empty || Id == Guid.Empty)
            throw new ArgumentException("Mandant, Gesellschaft, Person und Zeitaufzeichnung sind erforderlich.");
    }
}

internal sealed class RecordedShift
{
    public TimesheetKey Key { get; }
    public DateTimeOffset Start { get; }
    public DateTimeOffset End { get; }
    public IReadOnlyList<TimeInterval> Intervals { get; }
    public TimeTotals Totals { get; }

    public RecordedShift(TimesheetKey key, DateTimeOffset start, DateTimeOffset end, IEnumerable<TimeInterval> intervals)
    {
        key.Validate();
        ArgumentNullException.ThrowIfNull(intervals);
        var entries = intervals.ToArray();
        if (entries.Length == 0 || entries.Any(i => i.Kind is not (TimeKind.Work or TimeKind.Travel or TimeKind.Break)))
            throw new ArgumentException("Nur Arbeits-, Fahrt- und Pausenabschnitte sind zulässig.", nameof(intervals));

        Totals = ShiftIntervals.Summarize(start, end, entries);
        Key = key;
        Start = start;
        End = end;
        Intervals = Array.AsReadOnly(entries);
    }
}
