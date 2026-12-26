using CraftOS.FieldService;

// Compiled only inside the private Release copy of the real FieldService project.
if (DiaryDayScope.TryBerlinWindow(new(1999, 12, 31), out _, out _) ||
    DiaryDayScope.TryBerlinWindow(new(2200, 1, 1), out _, out _))
    throw new InvalidOperationException("Berlin window outside the pilot range.");

using var output = new StreamWriter(args.Single()) { NewLine = "\n" };
DateTime? previousEnd = null;
int days = 0, shortDays = 0, longDays = 0;
for (var day = new DateOnly(2000, 1, 1); day.Year <= 2199; day = day.AddDays(1))
{
    if (!DiaryDayScope.TryBerlinWindow(day, out var start, out var end) ||
        start.Kind != DateTimeKind.Utc || end.Kind != DateTimeKind.Utc ||
        (previousEnd.HasValue && previousEnd != start))
        throw new InvalidOperationException($"Missing or discontinuous Berlin window on {day:yyyy-MM-dd}.");
    switch ((end - start).TotalHours)
    {
        case 23: shortDays++; break;
        case 24: break;
        case 25: longDays++; break;
        default: throw new InvalidOperationException($"Unexpected day length on {day:yyyy-MM-dd}: {start:O} to {end:O}");
    }
    output.WriteLine(FormattableString.Invariant($"{day:yyyy-MM-dd}|{start:O}|{end:O}"));
    previousEnd = end;
    days++;
}

Console.WriteLine($"C# {days} days, {shortDays} short, {longDays} long");
if (days != 73049 || shortDays != 200 || longDays != 200)
    throw new InvalidOperationException("Berlin transitions differ from the reviewed fixture.");
