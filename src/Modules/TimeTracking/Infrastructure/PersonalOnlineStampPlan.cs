using CraftOS.TimeTracking.Contracts.V1;

namespace CraftOS.TimeTracking;

// Internal trusted projection only, never deserialized from a request.
// Runtime must establish this from the same current personal session,
// native device key proof, registered revision and workplace under locks.
internal sealed record OnlineStampAuthority(StampWorkplace Workplace, Guid UserId, Guid MembershipId,
    Guid SessionId, Guid DeviceId, long DeviceRevision);

internal sealed record OnlineStampEntry(Guid CaseId, StampEvent Event, OnlineStampAuthority Source);

// All rows scoped to the requested existing case, ordered by exact UTC ticks.
// A runtime adapter must load this with the person lock, not from a cache.
internal sealed record OnlineStampCase(Guid Id, StampWorkplace Workplace, Guid UserId,
    Guid MembershipId, bool Resolved, IReadOnlyList<OnlineStampEntry> Events);

internal sealed record OnlineStampDecision(OnlineStampEntry Entry, bool Created)
{
    internal PersonalOnlineStampReceipt Receipt => new(Entry.CaseId, Entry.Event.Id,
        Entry.Event.Action switch
        {
            StampAction.Start => "start",
            StampAction.Pause => "pause",
            StampAction.Resume => "resume",
            _ => throw new InvalidOperationException()
        }, Entry.Event.At, Created);
}

// Pure decision only. No authority acquisition, signing, journal write,
// resolution or timesheet conversion. The caller must establish the exact
// same authority again before commit, and atomically persist fresh events.
internal static class PersonalOnlineStampPlan
{
    internal static OnlineStampDecision Decide(PostPersonalOnlineStamp request,
        OnlineStampAuthority current, OnlineStampCase? existingCase,
        OnlineStampEntry? existingEvent, bool anotherUnresolvedCase,
        Func<DateTimeOffset> serverUtc)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(serverUtc);
        if (!Valid(current) || request.CaseId == Guid.Empty || request.EventId == Guid.Empty ||
            request.DeviceId != current.DeviceId || request.DeviceRevision != current.DeviceRevision)
            throw new ArgumentException("Ungültiger Stempelnachweis.");
        var action = request.Action switch
        {
            "start" => StampAction.Start,
            "pause" => StampAction.Pause,
            "resume" => StampAction.Resume,
            _ => throw new ArgumentException("Ungültiger Stempelvorgang.")
        };

        // Event lookup is person-wide (not just within request.CaseId).
        // Validate the entire bounded chronological online history before
        // returning either a new decision or an idempotent historical receipt.
        var shift = new StampedShift(current.Workplace.Person);
        OnlineStampAuthority? last = null;
        var seen = new HashSet<Guid>();
        var sessions = new HashSet<Guid>();
        if (existingCase is { } active)
        {
            if (!OwnsCase(active, current, request.CaseId) || active.Events.Count < 1)
                throw new InvalidOperationException("Stempelvorgang nicht verfügbar.");
            foreach (var row in active.Events)
            {
                if (row.CaseId != active.Id || !ValidEntry(row) ||
                    row.Source.Workplace != current.Workplace || row.Source.UserId != current.UserId ||
                    row.Source.MembershipId != current.MembershipId || row.Source.DeviceId != current.DeviceId ||
                    !seen.Add(row.Event.Id))
                    throw new InvalidOperationException("Stempelverlauf nicht verfügbar.");
                CheckRevision(last, row.Source, sessions);
                if (last is null || last.DeviceRevision != row.Source.DeviceRevision)
                    sessions.Add(row.Source.SessionId);
                shift = shift.Append(row.Event, Connection(row.Source));
                last = row.Source;
            }
        }
        CheckRevision(last, current, sessions);

        // A replay still requires exact current authority, not merely a
        // historical matching device ID. It does not read the clock or write.
        if (existingEvent is { } previous)
        {
            if (previous.CaseId != request.CaseId || previous.Event.Id != request.EventId ||
                previous.Event.Action != action || previous.Source != current ||
                !ValidEntry(previous) || existingCase is null ||
                !existingCase.Events.Contains(previous))
                throw new InvalidOperationException("Stempelreferenz nicht verfügbar.");
            return new(previous, false);
        }

        if (anotherUnresolvedCase || seen.Contains(request.EventId) ||
            existingCase is not null && (existingCase.Resolved || existingCase.Events.Count >= 1024))
            throw new InvalidOperationException("Stempelvorgang nicht verfügbar.");

        if ((shift.Status, action) is not ((StampStatus.NotStarted, StampAction.Start) or
            (StampStatus.Working, StampAction.Pause) or (StampStatus.Paused, StampAction.Resume)))
            throw new InvalidOperationException("Stempelvorgang passt nicht zum aktuellen Zeitstatus.");
        var now = serverUtc();
        if (!ValidUtc(now) || shift.Events.Count > 0 && now <= shift.Events[^1].At)
            throw new InvalidOperationException("Serverzeit nicht verfügbar.");
        var stamp = new StampEvent(request.EventId, action, now, StampChannel.Mobile, current.DeviceId);
        return new(new(request.CaseId, stamp, current), true);
    }

    // Identity binds each issued revision to an immutable distinct personal
    // session; a renewed credential does not create a new issuance session.
    // The runtime must independently prove the actual revision records.
    private static void CheckRevision(OnlineStampAuthority? last, OnlineStampAuthority next,
        HashSet<Guid> sessions)
    {
        if (last is null) return;
        if (next.DeviceRevision < last.DeviceRevision ||
            (next.DeviceRevision == last.DeviceRevision
                ? next.SessionId != last.SessionId
                : sessions.Contains(next.SessionId)))
            throw new InvalidOperationException("Geräte-Revisionsnachweis nicht verfügbar.");
    }

    private static StampConnection Connection(OnlineStampAuthority source) =>
        new(source.DeviceId, StampChannel.Mobile, true, [new(source.Workplace.Person, null, true)]);

    private static bool OwnsCase(OnlineStampCase row, OnlineStampAuthority current, Guid id) =>
        row.Id == id && row.Workplace == current.Workplace && row.UserId == current.UserId &&
        row.MembershipId == current.MembershipId && row.Events is { Count: <= 1024 };

    private static bool ValidEntry(OnlineStampEntry row) => Valid(row.Source) &&
        row.CaseId != Guid.Empty && row.Event.Id != Guid.Empty && ValidUtc(row.Event.At) &&
        row.Event.Channel == StampChannel.Mobile && row.Event.ConnectionId == row.Source.DeviceId &&
        row.Event.Action is StampAction.Start or StampAction.Pause or StampAction.Resume;

    private static bool Valid(OnlineStampAuthority source) => source.Workplace.Person.TenantId != Guid.Empty &&
        source.Workplace.Person.CompanyId != Guid.Empty && source.Workplace.Person.EmployeeId != Guid.Empty &&
        source.Workplace.BranchId != Guid.Empty && source.UserId != Guid.Empty &&
        source.MembershipId != Guid.Empty && source.SessionId != Guid.Empty &&
        source.DeviceId != Guid.Empty && source.DeviceRevision > 0;

    private static bool ValidUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero &&
        now.UtcTicks > 0 && now.UtcTicks < DateTimeOffset.MaxValue.UtcTicks;
}
