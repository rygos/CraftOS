using CraftOS.Scheduling.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

internal static class TestCalendarEndpoints
{
    internal static void MapTestCalendars(this RouteGroupBuilder companies)
    {
        var links = companies.MapGroup("/test-calendars");
        links.MapGet("", (Guid tenantId, Guid companyId, IAppointmentCalendar calendar, CancellationToken ct) =>
            calendar.Connections(tenantId, companyId, ct));
        links.MapPost("/{provider}/authorize", (Guid tenantId, Guid companyId, string provider,
            IAppointmentCalendar calendar, CancellationToken ct) => calendar.BeginLink(tenantId, companyId, provider, ct));
        links.MapPost("/{provider}/complete", (Guid tenantId, Guid companyId, string provider, CalendarReturn input,
            IAppointmentCalendar calendar, CancellationToken ct) => calendar.CompleteLink(tenantId, companyId, provider, input, ct));
        links.MapPost("/{provider}/revoke", (Guid tenantId, Guid companyId, string provider,
            IAppointmentCalendar calendar, CancellationToken ct) => calendar.Disconnect(tenantId, companyId, provider, ct));
        links.MapPost("/{provider}/release", (Guid tenantId, Guid companyId, string provider, CalendarApproval input,
            IAppointmentCalendar calendar, CancellationToken ct) => calendar.Queue(tenantId, companyId, provider, input, ct));
        links.MapPost("/{provider}/send/{ticket:guid}", (Guid tenantId, Guid companyId, string provider, Guid ticket,
            IAppointmentCalendar calendar, CancellationToken ct) => calendar.Deliver(tenantId, companyId, provider, ticket, ct));
        links.MapPost("/{provider}/poll", (Guid tenantId, Guid companyId, string provider, CalendarWindow input,
            IAppointmentCalendar calendar, CancellationToken ct) => calendar.Poll(tenantId, companyId, provider, input, ct));
        links.MapPost("/{provider}/review", (Guid tenantId, Guid companyId, string provider, CalendarReview input,
            IAppointmentCalendar calendar, CancellationToken ct) => calendar.Acknowledge(tenantId, companyId, provider, input, ct));
    }
}
