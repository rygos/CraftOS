using System.Collections.Immutable;

namespace CraftOS.TimeTracking;

public enum StampChannel { Mobile = 1, StationaryNfc }
public enum StampAction { Start = 1, Pause, Resume, End }
public enum StampStatus { NotStarted, Working, Paused, Completed }

public readonly record struct StampScope(Guid TenantId, Guid CompanyId, Guid EmployeeId);
public readonly record struct StampEvent(Guid Id, StampAction Action, DateTimeOffset At,
    StampChannel Channel, Guid ConnectionId);

// Synthetic, trusted input for this attempt. A reference identifies an assignment, never a card UID.
public readonly record struct StampAssignment(StampScope Scope, Guid? CardAssignmentId, bool Active)
{
    public override string ToString() => nameof(StampAssignment);
}

public sealed record StampConnection(Guid Id, StampChannel Channel, bool Enabled,
    IReadOnlyList<StampAssignment> Assignments)
{
    public bool AllowsStationaryEnd(StampScope scope, Guid terminalId, Guid cardAssignmentId) =>
        scope.TenantId != Guid.Empty && scope.CompanyId != Guid.Empty && scope.EmployeeId != Guid.Empty &&
        Allows(scope, terminalId, StampChannel.StationaryNfc, cardAssignmentId);

    internal bool Allows(StampScope scope, StampEvent stamp, Guid? cardAssignmentId) =>
        Allows(scope, stamp.ConnectionId, stamp.Channel, cardAssignmentId);

    private bool Allows(StampScope scope, Guid sourceId, StampChannel channel, Guid? cardAssignmentId)
    {
        if (!Enabled || Id == Guid.Empty || Id != sourceId || Channel != channel ||
            Assignments is null) return false;
        var hasExpectedReference = Channel switch
        {
            StampChannel.Mobile => cardAssignmentId is null,
            StampChannel.StationaryNfc => cardAssignmentId is { } id && id != Guid.Empty,
            _ => false
        };
        if (!hasExpectedReference) return false;

        // Resolve before comparing the person. A second match must not be hidden by the scope filter.
        var matches = Assignments.Where(a => a.CardAssignmentId == cardAssignmentId).Take(2).ToArray();
        return matches is [{ Active: true } match] && match.Scope == scope;
    }
}

// One immutable, scoped sequence. A completed candidate has no effect on recorded times.
public sealed class StampedShift
{
    private readonly ImmutableDictionary<Guid, (StampEvent Event, Guid? Assignment)> accepted;

    public StampScope Scope { get; }
    public StampStatus Status { get; }
    public ImmutableList<StampEvent> Events { get; }
    public TimeShift? CompletedShift { get; }
    public TimeTotals? Totals { get; }

    public StampedShift(StampScope scope)
    {
        if (scope.TenantId == Guid.Empty || scope.CompanyId == Guid.Empty || scope.EmployeeId == Guid.Empty)
            throw new ArgumentException("Mandant, Gesellschaft und Person sind erforderlich.", nameof(scope));
        Scope = scope;
        Events = [];
        accepted = ImmutableDictionary<Guid, (StampEvent, Guid?)>.Empty;
    }

    public StampedShift Append(StampEvent stamp, StampConnection connection, Guid? cardAssignmentId = null)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (stamp.Id == Guid.Empty || stamp.At == DateTimeOffset.MinValue)
            throw new ArgumentException("Ereignisreferenz und Zeitpunkt sind erforderlich.", nameof(stamp));
        if (!connection.Allows(Scope, stamp, cardAssignmentId))
            throw new ArgumentException("Keine eindeutige aktive Zuordnung.", nameof(connection));

        stamp = stamp with { At = stamp.At.ToUniversalTime() };
        if (accepted.TryGetValue(stamp.Id, out var previous))
        {
            if (previous != (stamp, cardAssignmentId))
                throw new InvalidOperationException("Die Ereignisreferenz ist bereits anders belegt.");
            return this;
        }

        if (Events.Count > 0 && stamp.At <= Events[^1].At)
            throw new ArgumentException("Die Zeitpunkte müssen streng aufsteigen.", nameof(stamp));
        var next = (Status, stamp.Action) switch
        {
            (StampStatus.NotStarted, StampAction.Start) => StampStatus.Working,
            (StampStatus.Working, StampAction.Pause) => StampStatus.Paused,
            (StampStatus.Paused, StampAction.Resume) => StampStatus.Working,
            (StampStatus.Working or StampStatus.Paused, StampAction.End) => StampStatus.Completed,
            _ => throw new InvalidOperationException("Die Stempelung passt nicht zum aktuellen Zeitstatus.")
        };
        return new(this, stamp, cardAssignmentId, next);
    }

    private StampedShift(StampedShift prior, StampEvent stamp, Guid? assignment, StampStatus next)
    {
        Scope = prior.Scope;
        Events = prior.Events.Add(stamp);
        accepted = prior.accepted.Add(stamp.Id, (stamp, assignment));
        Status = next;
        if (next != StampStatus.Completed) return;

        var intervals = Events.Zip(Events.Skip(1), (fromEvent, toEvent) =>
            new TimeInterval(fromEvent.Action == StampAction.Pause ? TimeKind.Break : TimeKind.Work,
                fromEvent.At, toEvent.At)).ToImmutableArray();
        var shift = new TimeShift(Events[0].At, stamp.At, intervals);
        Totals = WorkingTimeProjection.Measure(shift);
        CompletedShift = shift;
    }
}
