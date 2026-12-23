using CraftOS.Scheduling.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

internal static class CalendarReconciliation
{
    internal static DeliveryStatus Receipt(DeliveryStatus source, RemoteSlot slot)
    {
        if (slot.Cancelled || slot.Version is null) throw new ProviderFailure("incomplete");
        var received = source with { Status = "delivered", ExternalId = slot.Id, Version = slot.Version };
        return Compare(received, slot);
    }

    internal static DeliveryStatus Compare(DeliveryStatus source, RemoteSlot slot)
    {
        if (slot.Id != source.ExternalId) throw new ProviderFailure("incomplete");
        if (!slot.Cancelled && !slot.Free && slot.Version == source.Version && source.StartUtc == slot.Start &&
            source.EndUtc == slot.End && source.Observation is null) return source;
        var difference = slot.Cancelled ? "deleted" : slot.Free ? "free" : "changed";
        if (source.Difference == difference && source.ExternalVersion == slot.Version &&
            source.ExternalStartUtc == slot.Start && source.ExternalEndUtc == slot.End) return source;
        return source with
        {
            Status = "conflict", Observation = Guid.NewGuid(), Difference = difference, ExternalVersion = slot.Version,
            ExternalStartUtc = slot.Start, ExternalEndUtc = slot.End
        };
    }

    internal static DeliveryStatus Acknowledge(DeliveryStatus source, Guid observation)
    {
        if (observation == Guid.Empty || source.Observation != observation ||
            source.Status is not ("conflict" or "reviewed")) throw Conflict();
        return source with { Status = "reviewed" };
    }

    internal static async Task<Action<CalendarSession>> Scan(DedicatedEvents provider, DeliveryStatus[] deliveries,
        DateOnly from, CancellationToken ct)
    {
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = start.AddDays(7);
        var window = await provider.Window(start, end, ct);
        var slots = window.ToDictionary(item => item.Id, StringComparer.Ordinal);
        List<DeliveryStatus> updates = [];
        foreach (var delivery in deliveries)
        {
            if (delivery.ExternalId is not string id) continue;
            // A missing event in the seven-day view may have moved. Read only the original, mapped ID.
            if (slots.TryGetValue(id, out var item)) updates.Add(Compare(delivery, item));
            else if (delivery.StartUtc < end && delivery.EndUtc > start)
                updates.Add(Compare(delivery, await provider.ById(id, ct)));
        }
        var busy = Busy(window, deliveries, start, end);
        return session =>
        {
            foreach (var row in updates) session.Deliveries[row.Ticket] = row;
            session.Link = session.Link with { CheckedUtc = DateTime.UtcNow, From = from, Busy = busy };
        };
    }

    internal static ExternalBusy[] Busy(RemoteSlot[] window, DeliveryStatus[] deliveries, DateTime start, DateTime end)
    {
        List<ExternalBusy> merged = [];
        foreach (var row in window.OrderBy(row => row.Start))
        {
            if (row.Cancelled || row.Free || row.Start is not DateTime a || row.End is not DateTime b ||
                a >= end || b <= start || deliveries.Any(d => d.ExternalId == row.Id ||
                    d.Status == "uncertain" && (row.Transaction == d.Ticket.ToString("D") ||
                    row.Id == "c" + d.Ticket.ToString("N")))) continue;
            var slot = new ExternalBusy(a < start ? start : a, b > end ? end : b);
            if (merged.Count == 0 || slot.StartUtc > merged[^1].EndUtc) merged.Add(slot);
            else if (slot.EndUtc > merged[^1].EndUtc) merged[^1] = merged[^1] with { EndUtc = slot.EndUtc };
        }
        return [.. merged];
    }
}
