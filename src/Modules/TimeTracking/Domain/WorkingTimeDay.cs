namespace CraftOS.TimeTracking;

// Target is the configured weekday value for the report date. Only rules apply to the rest of the window.
public sealed record DayModel(DateOnly From, DateOnly? UntilExclusive, TimeSpan Target, WorkingTimeRules Rules)
{
    public bool Includes(DateOnly day) => From <= day && (UntilExclusive == null || day < UntilExclusive);
}

public enum DayBalanceStatus { Available = 1, MissingModel, AmbiguousModel, UnreachableTarget, NoActivity }

public sealed record ShiftCheck(DateTimeOffset StartUtc, DateTimeOffset EndUtc, bool RulesClear,
    bool PredecessorKnown, IReadOnlyList<TimeWarning> Warnings);

public sealed record WorkingDayResult(DayBalanceStatus Status, TimeTotals Recorded, TimeSpan Gaps,
    TimeSpan? Target, TimeSpan? Credited, IReadOnlyList<ShiftCheck> Shifts)
{
    public TimeSpan? Difference => Credited - Target;
    public TimeSpan? Overtime => Difference < TimeSpan.Zero ? TimeSpan.Zero : Difference;
}

public static class WorkingTimeDay
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static DateOnly LocalDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Berlin).DateTime);

    public static (DateTimeOffset Start, DateTimeOffset End) Window(DateOnly day)
    {
        static DateTimeOffset Midnight(DateOnly date) =>
            TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue), Berlin);
        return (Midnight(day), Midnight(day.AddDays(1)));
    }

    // Supply the complete intersecting shifts for one person, plus only the preceding effective end.
    public static WorkingDayResult Evaluate(DateOnly day, IEnumerable<DayModel> models,
        IEnumerable<TimeShift> shifts, DateTimeOffset? priorShiftEnd)
    {
        ArgumentNullException.ThrowIfNull(models);
        ArgumentNullException.ThrowIfNull(shifts);
        var (start, end) = Window(day);
        if (priorShiftEnd == DateTimeOffset.MinValue || priorShiftEnd > start)
            throw new ArgumentException("Ungültiges Ende der vorherigen Schicht.", nameof(priorShiftEnd));
        var ordered = models.OrderBy(m => m.From).ToArray();
        foreach (var model in ordered)
        {
            if (model.UntilExclusive <= model.From || model.Target < TimeSpan.Zero)
                throw new ArgumentException("Ungültiger Modellzeitraum oder Sollwert.", nameof(models));
            model.Rules.Validate();
        }

        var checks = new List<ShiftCheck>();
        var recorded = new TimeTotals();
        var gaps = TimeSpan.Zero;
        var previous = priorShiftEnd;
        foreach (var shift in shifts.OrderBy(s => s.Start))
        {
            if (shift.Start >= end || shift.End <= start || shift.Start < previous)
                throw new ArgumentException("Schichten müssen den Tag schneiden und überschneidungsfrei sein.", nameof(shifts));
            var totals = WorkingTimeProjection.Measure(shift);
            var rules = WholeShiftRules(ordered, shift);
            var warnings = new List<TimeWarning>();
            if (rules is { } policy) WorkingTimeProjection.Check(policy, shift, totals, previous, warnings);
            checks.Add(new(shift.Start.ToUniversalTime(), shift.End.ToUniversalTime(),
                rules.HasValue, previous.HasValue, warnings.AsReadOnly()));
            previous = shift.End;

            var from = shift.Start < start ? start : shift.Start;
            var until = shift.End > end ? end : shift.End;
            var part = ShiftIntervals.Summarize(from, until, shift.Intervals
                .Where(i => i.Start < until && from < i.End)
                .Select(i => new TimeInterval(i.Kind, i.Start < from ? from : i.Start, i.End > until ? until : i.End)));
            recorded = new(recorded.Work + part.Work, recorded.Travel + part.Travel,
                recorded.Break + part.Break, TimeSpan.Zero);
            gaps += until - from - part.Work - part.Travel - part.Break;
        }

        var applicable = ordered.Where(m => m.Includes(day)).ToArray();
        if (applicable.Length != 1)
            return new(applicable.Length == 0 ? DayBalanceStatus.MissingModel : DayBalanceStatus.AmbiguousModel,
                recorded, gaps, null, null, checks.AsReadOnly());
        var chosen = applicable[0];
        var status = chosen.Target > end - start ? DayBalanceStatus.UnreachableTarget :
            recorded == default ? DayBalanceStatus.NoActivity : DayBalanceStatus.Available;
        return new(status, recorded, gaps, chosen.Target,
            status == DayBalanceStatus.Available ? chosen.Rules.Credit(recorded) : null, checks.AsReadOnly());
    }

    // A change of target alone does not change a warning. A gap, overlap or rule change is indeterminate.
    private static WorkingTimeRules? WholeShiftRules(DayModel[] models, TimeShift shift)
    {
        var first = LocalDate(shift.Start);
        var last = LocalDate(shift.End.AddTicks(-1));
        DateOnly? next = first;
        WorkingTimeRules? rules = null;
        foreach (var model in models)
        {
            if (model.From > last) break;
            if (model.UntilExclusive <= first) continue;
            var from = model.From < first ? first : model.From;
            if (from != next || rules.HasValue && rules != model.Rules) return null;
            rules = model.Rules;
            next = model.UntilExclusive;
        }
        return next <= last ? null : rules;
    }
}
