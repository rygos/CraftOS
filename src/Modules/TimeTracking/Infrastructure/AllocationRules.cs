using System.Globalization;
using CraftOS.Context;
using CraftOS.TimeTracking.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

internal static class AllocationRules
{
    internal static bool Allowed(ModuleActor actor, bool write) =>
        actor.Can("timetracking.self.read") && actor.Can("timetracking.self.allocate") &&
        actor.Can("crm.customers.read") && actor.Can("projects.directory.read") &&
        actor.Can("projects.orders.read") && actor.Can("crm.properties.read") &&
        (!write || OwnTimeRules.CanRecord(actor) && actor.Can("timetracking.billability.set"));

    internal static (long Start, long End) Validate(AllocateTime input)
    {
        if (input.RequestId == Guid.Empty || input.CustomerId == Guid.Empty || input.ProjectId == Guid.Empty ||
            input.TaskId == Guid.Empty || input.ProjectRevision <= 0) throw Invalid();
        var start = OwnTimeRules.Instant(input.Start).UtcTicks;
        var end = OwnTimeRules.Instant(input.End).UtcTicks;
        return start < end ? (start, end) : throw Invalid();
    }

    // Recorded intervals are disjoint but preserve input order. Consecutive work spans may
    // cover the assignment together. A single tick of travel, break or missing time stops it.
    internal static bool Covered(RecordedShift shift, long start, long end)
    {
        if (start >= end || start < shift.Start.UtcTicks || end > shift.End.UtcTicks) return false;
        var cursor = start;
        foreach (var row in shift.Intervals.OrderBy(i => i.Start))
        {
            if (row.End.UtcTicks <= cursor) continue;
            if (row.Start.UtcTicks > cursor || row.Kind != TimeKind.Work) return false;
            cursor = row.End.UtcTicks;
            if (cursor >= end) return true;
        }
        return false;
    }

    internal static string Ticks(long duration) => duration.ToString(CultureInfo.InvariantCulture);

    private static AllocationTotals Totals(IEnumerable<AllocatedTime> items)
    {
        long billable = 0, nonBillable = 0;
        foreach (var entry in items)
        {
            var duration = (entry.End - entry.Start).Ticks;
            if (entry.Billable) billable += duration;
            else nonBillable += duration;
        }
        return new(Ticks(billable + nonBillable), Ticks(billable), Ticks(nonBillable));
    }

    internal static OwnAllocationPage Page(bool canAllocate, RecordedShift shift, IEnumerable<AllocatedTime> visible)
    {
        var rows = visible.OrderBy(e => e.Start).ThenBy(e => e.Id).ToArray();
        AllocationGroup[] Groups(Func<AllocatedTime, Guid> id, Func<AllocatedTime, string> label) =>
            rows.GroupBy(id).Select(g => new AllocationGroup(g.Key, label(g.First()), Totals(g))).ToArray();

        return new(canAllocate, Ticks(shift.Totals.Work.Ticks), Totals(rows),
            Groups(x => x.ProjectId, x => $"{x.ProjectNumber} · {x.ProjectName}"),
            Groups(x => x.Activity.OrderId, x => x.Activity.OrderNumber),
            Groups(x => x.Activity.TaskId, x => $"{x.Activity.OrderNumber} · {x.Activity.Package} · {x.Activity.Title}"),
            rows);
    }
}
