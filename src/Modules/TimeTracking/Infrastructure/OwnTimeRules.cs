using System.Globalization;
using System.Text.RegularExpressions;
using CraftOS.Context;
using CraftOS.TimeTracking.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

internal static partial class OwnTimeRules
{
    internal static bool CanRecord(ModuleActor actor) =>
        actor.Can("timetracking.self.read") && actor.Can("timetracking.self.write");

    internal static bool Allowed(ModuleActor actor, Guid company, bool write)
    {
        if (!actor.Companies.Any(c => c.Id == company)) throw Missing();
        return write ? CanRecord(actor) : actor.Can("timetracking.self.read");
    }

    // Reject omitted offsets and sub-tick fractions before parsing can infer or round either.
    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]{1,7})?(?:Z|[+-][0-9]{2}:[0-9]{2})\z")]
    private static partial Regex InstantFormat();

    internal static DateTimeOffset Instant(string? text) =>
        text is not null && InstantFormat().IsMatch(text) &&
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var instant)
            ? instant : throw Invalid();

    internal static TimeInterval Interval(OwnInterval? item)
    {
        if (item is null) throw Invalid();
        var kind = item.Kind switch
        {
            "Work" => TimeKind.Work,
            "Travel" => TimeKind.Travel,
            "Break" => TimeKind.Break,
            _ => throw Invalid()
        };
        return new(kind, Instant(item.Start), Instant(item.End));
    }

    internal static RecordedShift Validate(TimesheetKey key, RecordOwnTime input)
    {
        if (input.RequestId == Guid.Empty || input.Intervals is null) throw Invalid();
        try
        {
            return new(key, Instant(input.Start), Instant(input.End), input.Intervals.Select(Interval));
        }
        catch (ArgumentException)
        {
            throw Invalid();
        }
    }

    internal static RecordingResult Repeat(RecordedShift saved, RecordedShift proposed)
    {
        if (saved.Start != proposed.Start || saved.End != proposed.End ||
            !saved.Intervals.SequenceEqual(proposed.Intervals)) throw Conflict();
        return new(View(saved), false);
    }

    internal static OwnTimesheet View(RecordedShift shift)
    {
        static string Ticks(TimeSpan duration) => duration.Ticks.ToString(CultureInfo.InvariantCulture);
        var totals = shift.Totals;
        return new(shift.Key.Id, shift.Start.UtcDateTime, shift.End.UtcDateTime,
            shift.Intervals.Select(i => new RecordedInterval(i.Kind.ToString(), i.Start.UtcDateTime, i.End.UtcDateTime)).ToArray(),
            new(Ticks(totals.Work), Ticks(totals.Travel), Ticks(totals.Break)));
    }
}
