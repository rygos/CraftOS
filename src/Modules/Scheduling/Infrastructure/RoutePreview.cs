using CraftOS.Context;
using CraftOS.Scheduling.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed class RoutePreview(ITenantGate gate) : IRoutePreview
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

        var ids = new Dictionary<string, Guid>();
        var stops = new List<RouteStop>();
        foreach (var window in windows)
        {
            if (window?.Stop is not { Length: 1 } key || key[0] is < 'A' or > 'F' ||
                window.ServiceMinutes <= 0) throw Invalid();
            // Local letters have a stable tie order and never refer to calendar or personnel records.
            var id = new Guid(key[0], 0, 0, new byte[8]);
            if (!ids.TryAdd(key, id)) throw Invalid();
            var start = CalendarRules.Start(input.Day, window.EarliestStart, "Europe/Berlin");
            var end = CalendarRules.Start(input.Day, window.LatestEnd, "Europe/Berlin");
            if (end <= start) throw Invalid();
            stops.Add(new(id, start, end, window.ServiceMinutes));
        }

        var matrix = new Dictionary<(Guid, Guid), int?>();
        foreach (var leg in legs)
        {
            if (leg?.From is null || leg.To is null || !ids.TryGetValue(leg.From, out var from) ||
                !ids.TryGetValue(leg.To, out var to) || from == to) throw Invalid();
            if (leg.Unreachable ? leg.Minutes.HasValue : leg.Minutes is null or < 0) throw Invalid();
            if (!matrix.TryAdd((from, to), leg.Minutes)) throw Invalid();
        }

        var plan = RouteSequence.Find([.. stops], matrix);
        if (plan is null) return new("manual", null);

        var labels = ids.ToDictionary(pair => pair.Value, pair => pair.Key);
        var visits = new List<PreviewVisit>();
        foreach (var visit in plan.Visits)
        {
            var travel = visit.TravelMinutesFromPrevious;
            var wait = visits.Count == 0 ? 0 : (int)(visit.StartUtc - visits[^1].EndUtc).TotalMinutes - travel;
            visits.Add(new(labels[visit.Id], visit.StartUtc, visit.EndUtc, travel, wait));
        }
        return new("manual", new([.. visits], plan.TravelMinutes, visits.Sum(v => v.WaitMinutes)));
    }
}
