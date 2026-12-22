namespace CraftOS.TimeTracking;

// Target covers the entire validity period. All choices are supplied by the caller.
public sealed record WorkingTimeProfile(
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, TimeSpan Target,
    bool CreditWork, bool CreditTravel, bool CreditBreak,
    TimeSpan MaximumPerShift, TimeSpan MinimumRest)
{
    internal WorkingTimeRules Rules => new(CreditWork, CreditTravel, CreditBreak, MaximumPerShift, MinimumRest);
}

// Both projections use this same choice of credited kinds for balances and whole-shift warnings.
public readonly record struct WorkingTimeRules(bool CreditWork, bool CreditTravel, bool CreditBreak,
    TimeSpan MaximumPerShift, TimeSpan MinimumRest)
{
    internal TimeSpan Credit(TimeTotals totals) =>
        (CreditWork ? totals.Work : TimeSpan.Zero) +
        (CreditTravel ? totals.Travel : TimeSpan.Zero) +
        (CreditBreak ? totals.Break : TimeSpan.Zero);

    internal void Validate()
    {
        if (!CreditWork && !CreditTravel && !CreditBreak)
            throw new ArgumentException("Mindestens eine Zeitart muss anrechenbar sein.", "profile");
        if (MaximumPerShift <= TimeSpan.Zero)
            throw new ArgumentException("Die Höchstzeit je Schicht muss positiv sein.", "profile");
        if (MinimumRest <= TimeSpan.Zero)
            throw new ArgumentException("Die Mindestruhezeit muss positiv sein.", "profile");
    }
}

public readonly record struct TimeShift(
    DateTimeOffset Start, DateTimeOffset End, IReadOnlyList<TimeInterval> Intervals);

public enum TimeWarningKind { MaximumPerShift = 1, MinimumRest }

public readonly record struct TimeWarning(
    TimeWarningKind Kind, DateTimeOffset StartUtc, DateTimeOffset EndUtc, TimeSpan Actual, TimeSpan Limit);

public sealed record WorkingTimeBalance(
    TimeTotals Recorded, TimeSpan Gaps, TimeSpan Credited, TimeSpan Target, IReadOnlyList<TimeWarning> Warnings)
{
    public TimeSpan Difference => Credited - Target;
    public TimeSpan Overtime => Difference > TimeSpan.Zero ? Difference : TimeSpan.Zero;
}

public static class WorkingTimeProjection
{
    internal static TimeTotals Measure(TimeShift shift)
    {
        if (shift.Intervals is null || shift.Intervals.Count == 0)
            throw new ArgumentException("Jede Schicht braucht mindestens einen Abschnitt.", "shifts");

        var totals = ShiftIntervals.Summarize(shift.Start, shift.End, shift.Intervals);
        if (totals.Order != TimeSpan.Zero)
            throw new ArgumentException("Auftragszeiten sind keine eigenen Zeitabschnitte.", "shifts");
        return totals;
    }

    internal static void Check(WorkingTimeRules profile, TimeShift shift, TimeTotals totals,
        DateTimeOffset? priorEnd, List<TimeWarning> warnings)
    {
        if (priorEnd is { } end)
        {
            var rest = shift.Start - end;
            if (rest < TimeSpan.Zero)
                throw new ArgumentException("Schichten dürfen sich nicht überschneiden.", "shifts");
            if (rest < profile.MinimumRest)
                warnings.Add(new(TimeWarningKind.MinimumRest, end.ToUniversalTime(),
                    shift.Start.ToUniversalTime(), rest, profile.MinimumRest));
        }

        var credited = profile.Credit(totals);
        if (credited > profile.MaximumPerShift)
            warnings.Add(new(TimeWarningKind.MaximumPerShift, shift.Start.ToUniversalTime(),
                shift.End.ToUniversalTime(), credited, profile.MaximumPerShift));
    }

    // One person's complete set of shifts for one profile period. No local calendar or clock.
    public static WorkingTimeBalance Evaluate(WorkingTimeProfile profile, IEnumerable<TimeShift> shifts) =>
        Evaluate(profile, shifts, null);

    // The preceding shift is outside this period. Only its known end can affect the first rest check.
    public static WorkingTimeBalance Evaluate(WorkingTimeProfile profile, IEnumerable<TimeShift> shifts,
        DateTimeOffset? priorShiftEnd)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(shifts);
        if (profile.ValidUntil <= profile.ValidFrom)
            throw new ArgumentException("Der Gültigkeitszeitraum muss positiv sein.", nameof(profile));
        if (profile.Target < TimeSpan.Zero || profile.Target > profile.ValidUntil - profile.ValidFrom)
            throw new ArgumentException("Das Soll muss im Gültigkeitszeitraum erreichbar sein.", nameof(profile));
        profile.Rules.Validate();
        if (priorShiftEnd == DateTimeOffset.MinValue || priorShiftEnd > profile.ValidFrom)
            throw new ArgumentException("Die vorherige Schicht muss ein gültiges Ende spätestens zum Profilbeginn haben.",
                nameof(priorShiftEnd));

        var warnings = new List<TimeWarning>();
        var recorded = new TimeTotals();
        var gaps = TimeSpan.Zero;
        DateTimeOffset? lastEndInPeriod = null;
        foreach (var shift in shifts.OrderBy(s => s.Start))
        {
            if (shift.Start < profile.ValidFrom || shift.End > profile.ValidUntil)
                throw new ArgumentException("Das Profil muss die gesamte Schicht abdecken.", nameof(shifts));
            var totals = Measure(shift);
            Check(profile.Rules, shift, totals, lastEndInPeriod ?? priorShiftEnd, warnings);

            recorded = new(recorded.Work + totals.Work, recorded.Travel + totals.Travel,
                recorded.Break + totals.Break, TimeSpan.Zero);
            gaps += shift.End - shift.Start - totals.Work - totals.Travel - totals.Break;
            lastEndInPeriod = shift.End;
        }

        if (lastEndInPeriod is null)
            throw new ArgumentException("Mindestens eine Schicht ist erforderlich.", nameof(shifts));
        return new(recorded, gaps, profile.Rules.Credit(recorded), profile.Target, warnings.AsReadOnly());
    }
}
