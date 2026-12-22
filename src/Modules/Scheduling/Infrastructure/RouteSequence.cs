namespace CraftOS.Scheduling;

internal readonly record struct RouteStop(Guid Id, DateTimeOffset EarliestStart, DateTimeOffset LatestEnd,
    int ServiceMinutes);

internal readonly record struct RouteVisit(Guid Id, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    int TravelMinutesFromPrevious);

internal sealed record RoutePlan(RouteVisit[] Visits, long TravelMinutes);

internal static class RouteSequence
{
    private const int MaxStops = 6; // At most 720 permutations.

    // Minimize travel between stops only. Waiting is allowed, with no depot or return leg.
    // Every directed pair needs an entry: missing means unknown (invalid), null means unreachable.
    // A complete matrix with no feasible sequence yields no proposal.
    internal static RoutePlan? Find(RouteStop[] stops, IReadOnlyDictionary<(Guid From, Guid To), int?> travelMinutes)
    {
        ArgumentNullException.ThrowIfNull(stops);
        ArgumentNullException.ThrowIfNull(travelMinutes);
        if (stops.Length is < 1 or > MaxStops)
            throw new ArgumentOutOfRangeException(nameof(stops), $"Ein bis {MaxStops} Einsätze sind zulässig.");
        if (stops.Any(s => s.Id == Guid.Empty || s.ServiceMinutes <= 0 || s.EarliestStart >= s.LatestEnd) ||
            stops.Select(s => s.Id).Distinct().Count() != stops.Length)
            throw new ArgumentException("Jeder Einsatz braucht eine eindeutige Kennung, Dauer und Zeitfenster.", nameof(stops));

        // Visit permutations in lexicographic ID order and retain the first minimum on ties.
        var ordered = stops.OrderBy(s => s.Id).ToArray();
        var legs = new int?[stops.Length, stops.Length];
        for (int i = 0; i < ordered.Length; i++)
        for (int j = 0; j < ordered.Length; j++)
        {
            if (i == j) continue;
            if (!travelMinutes.TryGetValue((ordered[i].Id, ordered[j].Id), out var minutes) || minutes < 0)
                throw new ArgumentException("Eine gerichtete Fahrzeit fehlt oder ist negativ.", nameof(travelMinutes));
            legs[i, j] = minutes;
        }

        var used = new bool[stops.Length];
        var path = new RouteVisit[stops.Length];
        RoutePlan? best = null;
        Search(0, -1, 0);
        return best;

        void Search(int depth, int previous, long total)
        {
            if (best is not null && total >= best.TravelMinutes) return;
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
                int travel = 0;
                if (depth > 0)
                {
                    if (legs[previous, i] is not int minutes) continue;
                    travel = minutes;
                    var departure = path[depth - 1].EndUtc;
                    var drive = TimeSpan.FromMinutes(travel);
                    if (drive > stop.LatestEnd - departure) continue;
                    var arrival = departure + drive;
                    if (arrival > start) start = arrival;
                }

                var service = TimeSpan.FromMinutes(stop.ServiceMinutes);
                if (service > stop.LatestEnd - start) continue;
                path[depth] = new(stop.Id, start, start + service, travel);
                used[i] = true;
                Search(depth + 1, i, total + travel);
                used[i] = false;
            }
        }
    }
}
