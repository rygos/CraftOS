using System.Collections.Immutable;

namespace CraftOS.TimeTracking;

// A branch is part of the admission context, not inferred from a terminal or card.
public readonly record struct StampWorkplace(StampScope Person, Guid BranchId);

// A request-local domain candidate. Persistence, authenticated scope and the
// complete event manifest must be established by the future runtime adapter.
public sealed class PendingStampedShift
{
    private const int MaximumEvents = 1024;
    private readonly ImmutableDictionary<Guid, (StampEvent Event, Guid? Card)> admitted;
    public StampWorkplace Workplace { get; }
    public bool Withdrawn { get; }
    public ImmutableList<StampEvent> Events { get; }

    public PendingStampedShift(StampWorkplace workplace)
    {
        if (workplace.BranchId == Guid.Empty || workplace.Person.TenantId == Guid.Empty ||
            workplace.Person.CompanyId == Guid.Empty || workplace.Person.EmployeeId == Guid.Empty)
            throw new ArgumentException("Ein vollständiger Personalbezug ist erforderlich.", nameof(workplace));
        Workplace = workplace;
        Events = [];
        admitted = ImmutableDictionary<Guid, (StampEvent, Guid?)>.Empty;
    }

    private PendingStampedShift(PendingStampedShift prior, StampEvent? stamp, Guid? card)
    {
        Workplace = prior.Workplace;
        Withdrawn = stamp is null;
        Events = stamp is { } value ? prior.Events.Add(value) : prior.Events;
        admitted = stamp is { } entry ? prior.admitted.Add(entry.Id, (entry, card)) : prior.admitted;
    }

    private void Check(StampWorkplace current)
    {
        if (current != Workplace || Withdrawn)
            throw new InvalidOperationException("Der Stempelvorgang ist nicht mehr verfügbar.");
    }

    // Incoming evidence is not an interval. In particular an early NFC end
    // must not fabricate a continuous shift while offline mobile events arrive.
    public PendingStampedShift Admit(StampWorkplace current, StampEvent stamp, StampConnection connection,
        Guid? cardAssignmentId = null)
    {
        Check(current);
        ArgumentNullException.ThrowIfNull(connection);
        if (stamp.Id == Guid.Empty || stamp.At == DateTimeOffset.MinValue ||
            stamp.Action is not (StampAction.Start or StampAction.Pause or StampAction.Resume or StampAction.End) ||
            !connection.Allows(Workplace.Person, stamp, cardAssignmentId))
            throw new ArgumentException("Ungültiger Stempelnachweis.", nameof(stamp));
        stamp = stamp with { At = stamp.At.ToUniversalTime() };
        if (admitted.TryGetValue(stamp.Id, out var previous))
        {
            if (previous != (stamp, cardAssignmentId))
                throw new InvalidOperationException("Die Ereignisreferenz ist bereits anders belegt.");
            return this;
        }
        if (Events.Count >= MaximumEvents)
            throw new InvalidOperationException("Zu viele Stempelereignisse.");
        return new(this, stamp, cardAssignmentId);
    }

    public PendingStampedShift Withdraw(StampWorkplace current)
    {
        if (current != Workplace) throw new InvalidOperationException("Ungültiger Personalbezug.");
        return Withdrawn ? this : new(this, null, null);
    }

    // A conservative pending guard; unknown start/end does not imply zero
    // time. The end instant itself is excluded at a Berlin month boundary.
    // Previously approved months remain immutable; this is a guard for new
    // publication, not a way to rewrite an existing approval.
    public bool BlocksMonth(DateOnly month)
    {
        var (start, end) = MonthWindow(month);
        if (Withdrawn || Events.Count == 0) return false;
        var starts = Events.Where(e => e.Action == StampAction.Start).Take(2).ToArray();
        var ends = Events.Where(e => e.Action == StampAction.End).Take(2).ToArray();
        // Contradictory boundaries cannot establish a safe window.
        if (starts.Length > 1 || ends.Length > 1 ||
            starts.Length == 1 && ends.Length == 1 && starts[0].At >= ends[0].At ||
            starts.Length == 1 && Events.Any(e => e.At < starts[0].At) ||
            ends.Length == 1 && Events.Any(e => e.At > ends[0].At))
            return true;
        return (starts.Length == 0 || starts[0].At < end) &&
            (ends.Length == 0 || ends[0].At > start);
    }

    // The ordered manifest is explicit, never inferred merely because Start and
    // End have arrived. This only produces a candidate; no journal, timesheet
    // or month is changed. The adapter must repeat the approved-month guard in
    // the same transaction that would eventually persist a real shift.
    public ResolvedStampedShift Reconcile(StampWorkplace current, IReadOnlyList<Guid> orderedManifest,
        IReadOnlySet<DateOnly> approvedMonths)
    {
        Check(current);
        ArgumentNullException.ThrowIfNull(orderedManifest);
        ArgumentNullException.ThrowIfNull(approvedMonths);
        if (orderedManifest.Count != Events.Count || orderedManifest.Count < 2)
            throw new InvalidOperationException("Der vollständige Ereignisnachweis fehlt.");
        var ordered = Events.OrderBy(e => e.At).ToArray();
        if (!ordered.Select(e => e.Id).SequenceEqual(orderedManifest))
            throw new InvalidOperationException("Der Ereignisnachweis stimmt nicht überein.");

        // Reuse the chronological state machine with only evidence admitted
        // earlier; the snapshot is not a new authorization or card lookup.
        var shift = new StampedShift(Workplace.Person);
        foreach (var stamp in ordered)
        {
            var assignment = admitted[stamp.Id].Card;
            var evidence = new StampConnection(stamp.ConnectionId, stamp.Channel, true,
                [new(Workplace.Person, assignment, true)]);
            shift = shift.Append(stamp, evidence, assignment);
        }
        if (shift.CompletedShift is not { } completed)
            throw new InvalidOperationException("Die Schicht ist nicht vollständig.");
        if (approvedMonths.Any(month =>
        {
            var (start, end) = MonthWindow(month);
            return completed.Start < end && start < completed.End;
        }))
            throw new InvalidOperationException("Eine bereits freigegebene Monatszeit bleibt unverändert.");
        return new ResolvedStampedShift(Workplace, completed);
    }

    internal static (DateTimeOffset Start, DateTimeOffset End) MonthWindow(DateOnly month)
    {
        if (month.Day != 1 || month.Year is < 2 or > 9998)
            throw new ArgumentException("Der erste Kalendertag eines Monats ist erforderlich.", nameof(month));
        return (WorkingTimeDay.Window(month).Start, WorkingTimeDay.Window(month.AddMonths(1)).Start);
    }
}

// Exact candidate totals for a selected Berlin month, without writing or
// approving any times. Half-open intervals prevent double counting at midnight.
public sealed record ResolvedStampedShift
{
    public StampWorkplace Workplace { get; }
    public TimeShift Shift { get; }
    internal ResolvedStampedShift(StampWorkplace workplace, TimeShift shift)
    {
        Workplace = workplace;
        Shift = shift;
    }

    public TimeTotals Month(DateOnly month)
    {
        var (start, end) = PendingStampedShift.MonthWindow(month);
        var from = Shift.Start > start ? Shift.Start : start;
        var until = Shift.End < end ? Shift.End : end;
        if (until <= from) return default;
        return ShiftIntervals.Summarize(from, until, Shift.Intervals
            .Where(i => i.Start < until && from < i.End)
            .Select(i => new TimeInterval(i.Kind, i.Start < from ? from : i.Start, i.End > until ? until : i.End)));
    }
}
