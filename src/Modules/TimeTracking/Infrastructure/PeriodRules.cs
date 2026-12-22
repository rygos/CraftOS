using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.TimeTracking.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

internal readonly record struct PeriodRange(string Month, long Start, long End)
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    internal static PeriodRange Closed(string month, DateTimeOffset now)
    {
        if (month.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var first) ||
            first == DateOnly.MinValue || first == new DateOnly(9999, 12, 1)) throw Invalid();

        // Convert each local midnight independently. A Berlin month is not always N * 24 hours.
        static long Boundary(DateOnly day) =>
            TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), Berlin).Ticks;
        var end = Boundary(first.AddMonths(1));
        if (end > now.UtcTicks) throw Conflict();
        return new(month, Boundary(first), end);
    }
}

internal sealed record PeriodActivity(int Position, TimeKind Kind, long Start, long End);
internal sealed record PeriodAllocation(Guid Id, long Start, long End);
internal sealed record PeriodShift(Guid Sheet, long Version, Guid? CorrectionId, long Start, long End,
    PeriodActivity[] Activities, PeriodAllocation[] Allocations);
internal sealed record MonthSnapshot(PeriodReport Report, string Sources, string SourceKey);

internal static class PeriodRules
{
    internal static bool Own(ModuleActor actor) =>
        actor.Can("timetracking.self.read") && actor.Can("timetracking.self.submit");

    internal static bool Review(ModuleActor actor, bool decide) =>
        actor.Can("timetracking.self.read") && actor.Can("timetracking.periods.read") &&
        (!decide || actor.Can("timetracking.periods.decide"));

    internal static PeriodShift Clip(PeriodRange range, VersionedShift state, IEnumerable<PeriodAllocation> entries)
    {
        var shift = state.Effective;
        var start = Math.Max(range.Start, shift.Start.UtcTicks);
        var end = Math.Min(range.End, shift.End.UtcTicks);
        if (start >= end) throw Conflict();

        // Preserve the original position even when the recording was entered out of order.
        var activities = shift.Intervals.Select((i, position) => new PeriodActivity(position, i.Kind,
            Math.Max(start, i.Start.UtcTicks), Math.Min(end, i.End.UtcTicks)))
            .Where(i => i.Start < i.End).OrderBy(i => i.Start).ToArray();
        var allocations = entries.Where(a => a.Start < range.End && range.Start < a.End)
            .OrderBy(a => a.Start).Select(a =>
            {
                if (!AllocationRules.Covered(shift, a.Start, a.End)) throw Conflict();
                return new PeriodAllocation(a.Id, Math.Max(start, a.Start), Math.Min(end, a.End));
            }).ToArray();
        return new(shift.Key.Id, state.Version, state.CorrectionId, start, end, activities, allocations);
    }

    internal static MonthSnapshot Snapshot(IReadOnlyList<PeriodShift> shifts)
    {
        var intervals = new List<RecordedInterval>();
        long work = 0, travel = 0, pause = 0, gaps = 0;
        void Gap(long start, long end)
        {
            if (start == end) return;
            gaps += end - start;
            intervals.Add(new("Gap", new(start, DateTimeKind.Utc), new(end, DateTimeKind.Utc)));
        }

        foreach (var shift in shifts)
        {
            var cursor = shift.Start;
            foreach (var activity in shift.Activities)
            {
                Gap(cursor, activity.Start);
                var ticks = activity.End - activity.Start;
                switch (activity.Kind)
                {
                    case TimeKind.Work: work += ticks; break;
                    case TimeKind.Travel: travel += ticks; break;
                    case TimeKind.Break: pause += ticks; break;
                    default: throw Conflict();
                }
                intervals.Add(new(activity.Kind.ToString(), new(activity.Start, DateTimeKind.Utc),
                    new(activity.End, DateTimeKind.Utc)));
                cursor = activity.End;
            }
            Gap(cursor, shift.End);
        }

        static string Ticks(long ticks) => ticks.ToString(CultureInfo.InvariantCulture);
        var report = new PeriodReport(new(Ticks(work), Ticks(travel), Ticks(pause), Ticks(gaps)), intervals.ToArray());
        var sources = JsonSerializer.SerializeToUtf8Bytes(shifts);
        return new(report, System.Text.Encoding.UTF8.GetString(sources), Convert.ToHexString(SHA256.HashData(sources)));
    }

    // Bind a preview to the current personal scope and submission history. Authorization
    // and eligibility are always checked independently under the person lock.
    internal static string Preview(ModuleActor actor, Guid company, Guid employee, Guid branch, PeriodRange range,
        Guid? latest, string sourceKey) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            actor.TenantId, company, employee, branch, actor.MembershipId, actor.UserId, range, latest, sourceKey
        })));
}
