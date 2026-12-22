using System.Globalization;
using CraftOS.HumanResources.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.HumanResources;

internal static class AbsenceRules
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    internal static (DateTimeOffset Start, DateTimeOffset End) Window(AbsenceInput input)
    {
        if (input.Kind is not ("vacation" or "illness" or "school") || input.AllDay is null ||
            input.From.Year < 2000 || input.Through.Year > 2199 || input.Through < input.From) throw Invalid();

        if (input.AllDay.Value)
        {
            if (input.StartAt is not null || input.EndAt is not null) throw Invalid();
            return (Utc(input.From, "00:00"), Utc(input.Through.AddDays(1), "00:00"));
        }
        var start = Utc(input.From, input.StartAt);
        var end = Utc(input.Through, input.EndAt);
        if (end <= start) throw Invalid();
        return (start, end);
    }

    private static DateTimeOffset Utc(DateOnly day, string? clock)
    {
        if (!TimeOnly.TryParseExact(clock, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw Invalid();
        var local = day.ToDateTime(time);
        if (Berlin.IsInvalidTime(local) || Berlin.IsAmbiguousTime(local)) throw Invalid();
        return TimeZoneInfo.ConvertTimeToUtc(local, Berlin);
    }

    internal static AbsenceInput Local(string kind, bool allDay, DateTimeOffset start, DateTimeOffset end)
    {
        var from = TimeZoneInfo.ConvertTime(start, Berlin);
        var until = TimeZoneInfo.ConvertTime(end, Berlin);
        var last = DateOnly.FromDateTime(until.DateTime);
        return new(kind, allDay, DateOnly.FromDateTime(from.DateTime), allDay ? last.AddDays(-1) : last,
            allDay ? null : from.ToString("HH:mm", CultureInfo.InvariantCulture),
            allDay ? null : until.ToString("HH:mm", CultureInfo.InvariantCulture));
    }
}
