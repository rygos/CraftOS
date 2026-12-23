using System.Text.Json.Serialization;

namespace CraftOS.Scheduling.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LocalAddress(string? Postcode, string? Street, string? HouseNumber);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LocalStop(RouteWindow? Window, LocalAddress? Address);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LocalRoute(DateOnly Day, LocalStop[]? Stops);

public sealed record RouteProfile(string? Version, LocalAddress[] Addresses);
public sealed record LocalVisit(string Stop, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    decimal TravelSeconds, decimal WaitSeconds);
public sealed record LocalItinerary(LocalVisit[] Visits, decimal TravelSeconds, decimal WaitSeconds);
public sealed record LocalRouteResult(string Source, string State, LocalItinerary? Plan);
