using System.Text.Json.Serialization;

namespace CraftOS.Scheduling.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RouteWindow(string? Stop, string? EarliestStart, string? LatestEnd, int ServiceMinutes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ManualLeg(string? From, string? To, int? Minutes, bool Unreachable = false);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ManualRoute(DateOnly Day, RouteWindow[]? Stops, ManualLeg[]? Legs);

public sealed record PreviewVisit(string Stop, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    int TravelMinutes, int WaitMinutes);
public sealed record PreviewItinerary(PreviewVisit[] Visits, long TravelMinutes, int WaitMinutes);
public sealed record RoutePreviewResult(string Source, PreviewItinerary? Plan);

public interface IRoutePreview
{
    Task<RouteProfile> Profile(Guid tenant, Guid company, CancellationToken ct);
    Task<LocalRouteResult> PreviewLocal(Guid tenant, Guid company, LocalRoute input, CancellationToken ct);
    Task<RoutePreviewResult> Preview(Guid tenant, Guid company, ManualRoute input, CancellationToken ct);
}
