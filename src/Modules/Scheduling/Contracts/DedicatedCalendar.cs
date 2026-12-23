using System.Text.Json.Serialization;

namespace CraftOS.Scheduling.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CalendarReturn(string? State, string? Code);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CalendarApproval(Guid Appointment, long Revision);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CalendarWindow(DateOnly From);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CalendarReview(Guid Ticket, Guid Observation);
public sealed record CalendarLogin(string Url, string State);
public sealed record ExternalBusy(DateTime StartUtc, DateTime EndUtc);
public sealed record DeliveryStatus(Guid Ticket, Guid Appointment, long Revision, string Status, DateTime StartUtc,
    DateTime EndUtc, string Zone, string? ExternalId, string? Version, Guid? Observation, string? Difference,
    string? ExternalVersion, DateTime? ExternalStartUtc, DateTime? ExternalEndUtc);
public sealed record CalendarConnection(string Provider, string Status, DateTime? CheckedUtc, DateOnly? From, ExternalBusy[] Busy,
    DeliveryStatus[] Deliveries);

public interface IDedicatedCalendar
{
    Task<CalendarConnection[]> Connections(Guid tenant, Guid company, CancellationToken ct);
    Task<CalendarLogin> BeginLink(Guid tenant, Guid company, string provider, CancellationToken ct);
    Task<CalendarConnection> CompleteLink(Guid tenant, Guid company, string provider, CalendarReturn input, CancellationToken ct);
    Task<CalendarConnection> Disconnect(Guid tenant, Guid company, string provider, CancellationToken ct);
    Task<CalendarConnection> Queue(Guid tenant, Guid company, string provider, CalendarApproval input, CancellationToken ct);
    Task<CalendarConnection> Deliver(Guid tenant, Guid company, string provider, Guid ticket, CancellationToken ct);
    Task<CalendarConnection> Poll(Guid tenant, Guid company, string provider, CalendarWindow window, CancellationToken ct);
    Task<CalendarConnection> Acknowledge(Guid tenant, Guid company, string provider, CalendarReview input, CancellationToken ct);
}

// Revalidate the actual request credential before provider work and publishing results.
public interface IDedicatedCalendarSession
{
    Task Check(bool synthetic, CancellationToken ct);
}
