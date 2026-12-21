using CraftOS.Scheduling.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class SchedulingEndpoints
{
    public static void MapScheduling(this IEndpointRouteBuilder endpoints)
    {
        var scheduling = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/scheduling")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(16384)).WithTags("Scheduling");
        scheduling.MapGet("/access", (Guid tenantId, IAppointmentCalendar calendar, CancellationToken ct) =>
            calendar.Access(tenantId, ct));
        var companies = scheduling.MapGroup("/companies/{companyId:guid}");
        var calendar = companies.MapGroup("/appointments");
        calendar.MapGet("", (Guid tenantId, Guid companyId, DateOnly? from, int? days,
            IAppointmentCalendar service, CancellationToken ct) =>
            service.List(tenantId, companyId, from, days, ct));
        calendar.MapPost("", (Guid tenantId, Guid companyId, NewAppointments input,
            IAppointmentCalendar service, CancellationToken ct) => service.Create(tenantId, companyId, input, ct));
        calendar.MapGet("/{id:guid}", (Guid tenantId, Guid companyId, Guid id,
            IAppointmentCalendar service, CancellationToken ct) => service.Read(tenantId, companyId, id, ct));
        calendar.MapPost("/{id:guid}/move", (Guid tenantId, Guid companyId, Guid id, MoveAppointment input,
            IAppointmentCalendar service, CancellationToken ct) => service.Move(tenantId, companyId, id, input, ct));
        calendar.MapPost("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, EditAppointment input,
            IAppointmentCalendar service, CancellationToken ct) => service.Change(tenantId, companyId, id, input, ct));
    }
}
