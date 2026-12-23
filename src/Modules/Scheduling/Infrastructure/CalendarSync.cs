using CraftOS.Context;

namespace CraftOS.Scheduling;

internal enum CalendarProvider { Unknown, Outlook, Google }
internal enum ConnectionAccess { None, Authorized, Revoked }

internal readonly record struct CalendarTarget(Guid Tenant, Guid Company, CalendarProvider Provider,
    Guid Connection, Guid Calendar);
internal readonly record struct CalendarSlot(Guid Appointment, long Revision, DateOnly Day, string At,
    string Zone, int Minutes);

// Current trusted release for one target and one exact appointment version, checked even on replay.
internal sealed record CalendarRelease(CalendarTarget Target, ConnectionAccess Access,
    bool CalendarReleased, CalendarSlot? ReleasedSlot);

internal readonly record struct CalendarTransfer(Guid Appointment, long Revision, DateTime StartUtc,
    DateTime EndUtc, string Zone);
internal sealed record CalendarAck(CalendarTarget Target, CalendarTransfer Transfer, string ExternalId);

internal interface ICalendarSyncAdapter
{
    CalendarTarget Target { get; }
    // One receipt per target, appointment and revision. Null means unavailable.
    CalendarAck? Exchange(CalendarTransfer transfer);
}

internal enum CalendarSyncState
{
    Invalid, OutOfScope, Unauthorized, Revoked, CalendarNotReleased, AppointmentNotReleased,
    Unavailable, InvalidReceipt, Synchronized
}

internal readonly record struct CalendarSyncResult(CalendarSyncState State, string? ExternalId = null);

internal static class CalendarSync
{
    internal static CalendarSyncResult Run(CalendarTarget target, CalendarSlot slot,
        CalendarRelease release, ICalendarSyncAdapter adapter)
    {
        var rejected = Prepare(target, slot, release, adapter.Target, out var transfer);
        if (rejected.HasValue) return rejected.Value;
        CalendarAck? ack;
        try
        {
            ack = adapter.Exchange(transfer);
        }
        catch (TimeoutException)
        {
            return new(CalendarSyncState.Unavailable);
        }

        if (ack is null) return new(CalendarSyncState.Unavailable);
        if (ack.Target != target || ack.Transfer != transfer ||
            ack.Transfer.StartUtc.Kind != DateTimeKind.Utc || ack.Transfer.EndUtc.Kind != DateTimeKind.Utc ||
            string.IsNullOrWhiteSpace(ack.ExternalId) || ack.ExternalId.Any(char.IsControl))
            return new(CalendarSyncState.InvalidReceipt);
        return new(CalendarSyncState.Synchronized, ack.ExternalId);
    }

    internal static CalendarSyncResult? Prepare(CalendarTarget target, CalendarSlot slot,
        CalendarRelease release, CalendarTarget adapter, out CalendarTransfer transfer)
    {
        transfer = default;
        if (target.Tenant == Guid.Empty || target.Company == Guid.Empty || target.Connection == Guid.Empty ||
            target.Calendar == Guid.Empty || target.Provider is not (CalendarProvider.Outlook or CalendarProvider.Google))
            return new(CalendarSyncState.Invalid);
        if (target != release.Target || target != adapter) return new(CalendarSyncState.OutOfScope);
        if (release.Access == ConnectionAccess.Revoked) return new(CalendarSyncState.Revoked);
        if (release.Access != ConnectionAccess.Authorized) return new(CalendarSyncState.Unauthorized);
        if (!release.CalendarReleased) return new(CalendarSyncState.CalendarNotReleased);
        if (release.ReleasedSlot != slot) return new(CalendarSyncState.AppointmentNotReleased);
        if (slot.Appointment == Guid.Empty || slot.Revision <= 0 || slot.Minutes is < 5 or > 1440)
            return new(CalendarSyncState.Invalid);

        DateTime start;
        try
        {
            start = CalendarRules.Start(slot.Day, slot.At, slot.Zone);
        }
        catch (ModuleException ex) when (ex.Failure == Failure.Invalid)
        {
            return new(CalendarSyncState.Invalid);
        }

        transfer = new CalendarTransfer(slot.Appointment, slot.Revision, start,
            start.AddMinutes(slot.Minutes), slot.Zone);
        return null;
    }
}
