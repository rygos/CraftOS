namespace CraftOS.Scheduling;

internal readonly record struct RouteStop(Guid Id, DateTimeOffset EarliestStart, DateTimeOffset LatestEnd,
    TimeSpan Service);

internal readonly record struct RouteVisit(Guid Id, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    TimeSpan TravelFromPrevious, TimeSpan Wait);

internal sealed record RoutePlan(RouteVisit[] Visits, TimeSpan Travel);

internal static class RouteSequence
{
    private const int MaxStops = 6; // At most 720 permutations.

    // Minimize travel between stops only. Waiting is allowed, with no depot or return leg.
    // Every directed pair needs an entry: missing means unknown (invalid), null means unreachable.
    // A complete matrix with no feasible sequence yields no proposal.
    internal static RoutePlan? Find(RouteStop[] stops, IReadOnlyDictionary<(Guid From, Guid To), TimeSpan?> travel)
    {
        ValidateStops(stops);
        ArgumentNullException.ThrowIfNull(travel);
        if (travel.Count != stops.Length * (stops.Length - 1))
            throw new ArgumentException("Die Fahrzeitmatrix passt nicht zu den Einsätzen.", nameof(travel));
        return SearchOrders(stops, travel);
    }

    internal static void ValidateStops(RouteStop[] stops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        if (stops.Length is < 2 or > MaxStops)
            throw new ArgumentOutOfRangeException(nameof(stops), $"Zwei bis {MaxStops} Einsätze sind zulässig.");
        if (stops.Any(s => s.Id == Guid.Empty || s.Service <= TimeSpan.Zero || s.EarliestStart >= s.LatestEnd) ||
            stops.Select(s => s.Id).Distinct().Count() != stops.Length)
            throw new ArgumentException("Jeder Einsatz braucht eine eindeutige Kennung, Dauer und Zeitfenster.", nameof(stops));
    }

    private static RoutePlan? SearchOrders(RouteStop[] stops, IReadOnlyDictionary<(Guid, Guid), TimeSpan?> travel)
    {
        // Visit permutations in lexicographic ID order and retain the first minimum on ties.
        var ordered = stops.OrderBy(s => s.Id).ToArray();
        var legs = new TimeSpan?[stops.Length, stops.Length];
        for (int i = 0; i < ordered.Length; i++)
        for (int j = 0; j < ordered.Length; j++)
        {
            if (i == j) continue;
            if (!travel.TryGetValue((ordered[i].Id, ordered[j].Id), out var duration) || duration < TimeSpan.Zero)
                throw new ArgumentException("Eine gerichtete Fahrzeit fehlt oder ist negativ.", nameof(travel));
            legs[i, j] = duration;
        }

        var used = new bool[stops.Length];
        var path = new RouteVisit[stops.Length];
        RoutePlan? best = null;
        Search(0, -1, TimeSpan.Zero);
        return best;

        void Search(int depth, int previous, TimeSpan total)
        {
            if (best is not null && total >= best.Travel) return;
            if (depth == path.Length)
            {
                best = new([.. path], total);
                return;
            }

            for (int i = 0; i < ordered.Length; i++)
            {
                if (used[i]) continue;
                var stop = ordered[i];
                var start = stop.EarliestStart.ToUniversalTime();
                var drive = TimeSpan.Zero;
                var wait = TimeSpan.Zero;
                if (depth > 0)
                {
                    if (legs[previous, i] is not TimeSpan duration) continue;
                    drive = duration;
                    var departure = path[depth - 1].EndUtc;
                    // Compare against the remaining window before adding even very large durations.
                    if (drive > stop.LatestEnd - departure) continue;
                    var arrival = departure + drive;
                    if (arrival > start) start = arrival;
                    else wait = start - arrival;
                }

                if (stop.Service > stop.LatestEnd - start) continue;
                path[depth] = new(stop.Id, start, start + stop.Service, drive, wait);
                used[i] = true;
                Search(depth + 1, i, total + drive);
                used[i] = false;
            }
        }
    }
}
