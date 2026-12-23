using CraftOS.Context;
using Microsoft.Extensions.Configuration;
using CraftOS.Scheduling.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class RoutePreview(ITenantGate gate, IConfiguration configuration) : IRoutePreview
{
    public Task<RoutePreviewResult> Preview(Guid tenant, Guid company, ManualRoute input, CancellationToken ct) =>
        gate.WithActor(tenant, actor =>
        {
            if (!actor.Can("scheduling.dispatch.read") || !actor.Companies.Any(c => c.Id == company))
                throw Forbidden();
            return Task.FromResult(Calculate(input));
        }, ct);

    internal static RoutePreviewResult Calculate(ManualRoute? input)
    {
        if (input?.Stops is not { Length: >= 2 and <= 6 } windows ||
            input.Legs is not { } legs || legs.Length != windows.Length * (windows.Length - 1)) throw Invalid();

        var (ids, stops) = Windows(input.Day, windows);
        var matrix = new Dictionary<(Guid, Guid), TimeSpan?>();
        foreach (var leg in legs)
        {
            if (leg?.From is null || leg.To is null || !ids.TryGetValue(leg.From, out var from) ||
                !ids.TryGetValue(leg.To, out var to) || from == to) throw Invalid();
            if (leg.Unreachable ? leg.Minutes.HasValue : leg.Minutes is null or < 0) throw Invalid();
            if (!matrix.TryAdd((from, to), leg.Minutes is int minutes ? TimeSpan.FromMinutes(minutes) : null))
                throw Invalid();
        }

        var plan = RouteSequence.Find(stops, matrix);
        if (plan is null) return new("manual", null);

        var labels = ids.ToDictionary(pair => pair.Value, pair => pair.Key);
        var visits = plan.Visits.Select(visit => new PreviewVisit(labels[visit.Id], visit.StartUtc, visit.EndUtc,
            Minutes(visit.TravelFromPrevious), Minutes(visit.Wait))).ToArray();
        return new("manual", new(visits, Minutes(plan.Travel), visits.Sum(v => v.WaitMinutes)));
    }

    private static (Dictionary<string, Guid> Ids, RouteStop[] Stops) Windows(DateOnly day, RouteWindow[] windows)
    {
        var ids = new Dictionary<string, Guid>();
        var stops = new List<RouteStop>();
        foreach (var window in windows)
        {
            if (window?.Stop is not { Length: 1 } key || key[0] is < 'A' or > 'F' ||
                window.ServiceMinutes <= 0) throw Invalid();
            // Local letters have a stable tie order and never refer to calendar or personnel records.
            var id = new Guid(key[0], 0, 0, new byte[8]);
            if (!ids.TryAdd(key, id)) throw Invalid();
            var start = CalendarRules.Start(day, window.EarliestStart, "Europe/Berlin");
            var end = CalendarRules.Start(day, window.LatestEnd, "Europe/Berlin");
            if (end <= start) throw Invalid();
            stops.Add(new(id, start, end, TimeSpan.FromMinutes(window.ServiceMinutes)));
        }

        return (ids, [.. stops]);
    }

    // V1 takes whole minutes on one local day. Never truncate a finer duration into this contract.
    private static int Minutes(TimeSpan duration)
    {
        if (duration.Ticks % TimeSpan.TicksPerMinute != 0) throw Invalid();
        return checked((int)(duration.Ticks / TimeSpan.TicksPerMinute));
    }
}
