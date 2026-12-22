using System.Globalization;
using CraftOS.Scheduling.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public static class ResourceRules
{
    public static int Peak(DateTime start, DateTime end,
        IEnumerable<(DateTime Start, DateTime End, int Quantity)> reservations)
    {
        if (start >= end) throw Invalid();
        var changes = new SortedDictionary<DateTime, int>();
        foreach (var slot in reservations.Where(r => r.Start < end && r.End > start))
        {
            if (slot.Quantity < 1 || slot.Start >= slot.End) throw Invalid();
            var left = slot.Start < start ? start : slot.Start;
            var right = slot.End > end ? end : slot.End;
            changes[left] = checked(changes.GetValueOrDefault(left) + slot.Quantity);
            changes[right] = checked(changes.GetValueOrDefault(right) - slot.Quantity);
        }
        int peak = 0, current = 0;
        foreach (var delta in changes.Values) peak = Math.Max(peak, current = checked(current + delta));
        return peak;
    }

    public static string Weather(WeatherCriteria? criteria, WeatherSample? sample, DateTime now)
    {
        if (criteria is null) return "independent";
        if (criteria.MaxWind is < 0 or > 300 || criteria.MinTemperature is < -80 or > 70) throw Invalid();
        if (sample is null || sample.IssuedUtc > now || sample.IssuedUtc < now.AddHours(-6)) return "unknown";
        if (criteria.Dry && sample.Rain || sample.Wind > criteria.MaxWind ||
            sample.Temperature < criteria.MinTemperature) return "unsuitable";
        return "suitable";
    }

    internal static (DateTime Start, DateTime End) Bounds(WorkWindow? window)
    {
        if (window is null || window.Minutes is < 5 or > 1440) throw Invalid();
        var start = CalendarRules.Start(window.Day, window.At, "Europe/Berlin");
        return (start, start.AddMinutes(window.Minutes));
    }

    public static WorkWindow[] Candidates(PreviewWork input)
    {
        if (input.Count is < 1 or > 24 || input.IntervalMinutes is < 5 or > 1440) throw Invalid();
        var (start, _) = Bounds(input.First);
        var first = TimeZoneInfo.ConvertTimeFromUtc(start, CalendarRules.Berlin);
        return Enumerable.Range(0, input.Count).Select(i =>
        {
            var next = first.AddMinutes(i * input.IntervalMinutes);
            return new WorkWindow(DateOnly.FromDateTime(next), next.ToString("HH:mm", CultureInfo.InvariantCulture),
                input.First!.Minutes);
        }).ToArray();
    }

    internal static DutyGaps Uncovered(DateTime start, DateTime end, ResourceReservation[] jobs)
    {
        DutyGap[] Gaps(string type)
        {
            var gaps = new List<DutyGap>();
            var cursor = start;
            foreach (var job in jobs.Where(j => j.DutyType == type).OrderBy(j => j.StartUtc))
            {
                if (job.StartUtc >= end) break;
                if (job.EndUtc <= cursor) continue;
                if (cursor < job.StartUtc) gaps.Add(new(cursor, job.StartUtc));
                cursor = job.EndUtc;
            }
            if (cursor < end) gaps.Add(new(cursor, end));
            return gaps.ToArray();
        }

        return new(Gaps("standby"), Gaps("emergency"));
    }

    public static void Validate(WorkResources? requirements)
    {
        if (requirements?.Items is not { Length: <= 32 } items || requirements.TeamId == Guid.Empty ||
            requirements.RequiredQualificationId == Guid.Empty ||
            requirements.DutyType is not (null or "standby" or "emergency") ||
            items.Any(x => x is null || x.ResourceId == Guid.Empty || x.Quantity is < 1 or > 999) ||
            items.Select(x => x.ResourceId).Distinct().Count() != items.Length ||
            requirements.RequiredJob is { } job && (string.IsNullOrWhiteSpace(job) || job.Length > 90 ||
                job.Any(char.IsControl))) throw Invalid();
    }
}
