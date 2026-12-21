namespace CraftOS.TimeTracking;

public enum TimeKind { Work = 1, Travel, Break, Order }

public readonly record struct TimeInterval(TimeKind Kind, DateTimeOffset Start, DateTimeOffset End);

public readonly record struct TimeTotals(TimeSpan Work, TimeSpan Travel, TimeSpan Break, TimeSpan Order);

public static class ShiftIntervals
{
    // One person's shift. Intervals are half-open and compared by instant, not wall time.
    public static TimeTotals Summarize(DateTimeOffset shiftStart, DateTimeOffset shiftEnd,
        IEnumerable<TimeInterval> intervals)
    {
        if (shiftEnd <= shiftStart)
            throw new ArgumentException("Das Schichtende muss nach dem Schichtbeginn liegen.", nameof(shiftEnd));
        ArgumentNullException.ThrowIfNull(intervals);

        var activityEnd = shiftStart;
        var orderEnd = shiftStart;
        var work = TimeSpan.Zero;
        var travel = TimeSpan.Zero;
        var pauses = TimeSpan.Zero;
        var orders = TimeSpan.Zero;

        foreach (var interval in intervals.OrderBy(i => i.Start))
        {
            var (kind, start, end) = interval;
            if (end <= start)
                throw new ArgumentException("Das Intervallende muss nach dem Beginn liegen.", nameof(intervals));
            if (start < shiftStart || end > shiftEnd)
                throw new ArgumentException("Das Intervall liegt nicht vollständig in der Schicht.", nameof(intervals));

            // Order allocations run in parallel and never increase the recorded work duration.
            if (kind == TimeKind.Order)
            {
                if (start < orderEnd)
                    throw new ArgumentException("Auftragszeiten überschneiden sich.", nameof(intervals));
                orders += end - start;
                orderEnd = end;
                continue;
            }

            if (start < activityEnd)
                throw new ArgumentException("Arbeits-, Fahrt- oder Pausenzeiten überschneiden sich.", nameof(intervals));
            var duration = end - start;
            switch (kind)
            {
                case TimeKind.Work: work += duration; break;
                case TimeKind.Travel: travel += duration; break;
                case TimeKind.Break: pauses += duration; break;
                default: throw new ArgumentOutOfRangeException(nameof(intervals), "Unbekannte Zeitart.");
            }
            activityEnd = end;
        }
        return new(work, travel, pauses, orders);
    }
}
