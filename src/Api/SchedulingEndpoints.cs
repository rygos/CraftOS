using CraftOS.Scheduling.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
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
        companies.MapTestCalendars();
        scheduling.MapGet("/resources/access", (Guid tenantId, IResourcePlanning service, CancellationToken ct) =>
            service.ResourceRights(tenantId, ct));
        var resources = companies.MapGroup("/resources");
        resources.MapGet("", (Guid tenantId, Guid companyId, DateOnly? day, string? at, int? minutes,
            IResourcePlanning service, CancellationToken ct) =>
            service.Capacity(tenantId, companyId, day, at, minutes, ct));
        resources.MapPost("", (Guid tenantId, Guid companyId, NewResource input,
            IResourcePlanning service, CancellationToken ct) => service.Register(tenantId, companyId, input, ct));
        resources.MapPost("/{id:guid}/share", (Guid tenantId, Guid companyId, Guid id, ShareResource input,
            IResourcePlanning service, CancellationToken ct) => service.Share(tenantId, companyId, id, input, ct));
        resources.MapPost("/weather", (Guid tenantId, Guid companyId, WeatherSample input,
            IResourcePlanning service, CancellationToken ct) => service.Report(tenantId, companyId, input, ct));
        resources.MapPost("/preview", (Guid tenantId, Guid companyId, PreviewWork input,
            IResourcePlanning service, CancellationToken ct) => service.Preview(tenantId, companyId, input, ct));
        resources.MapPost("/book", (Guid tenantId, Guid companyId, ReserveWork input,
            IResourcePlanning service, CancellationToken ct) => service.Reserve(tenantId, companyId, input, ct));
        companies.MapPost("/routes/preview", (Guid tenantId, Guid companyId, ManualRoute input,
            IRoutePreview service, CancellationToken ct) => service.Preview(tenantId, companyId, input, ct));
        companies.MapGet("/routes/local", (Guid tenantId, Guid companyId, IRoutePreview service, CancellationToken ct) =>
            service.Profile(tenantId, companyId, ct));
        companies.MapPost("/routes/local", (Guid tenantId, Guid companyId, LocalRoute input,
            IRoutePreview service, CancellationToken ct) => service.PreviewLocal(tenantId, companyId, input, ct));
        var mobile = companies.MapGroup("/mobile-orders");
        mobile.MapGet("/customers/{customerId:guid}/projects/{projectId:guid}", (Guid tenantId, Guid companyId,
            Guid customerId, Guid projectId, Guid? after, IMobileOrders service, CancellationToken ct) =>
            service.Read(tenantId, companyId, customerId, projectId, after, ct));
        mobile.MapGet("", (Guid tenantId, Guid companyId, Guid? after, IMobileOrders service, CancellationToken ct) =>
            service.List(tenantId, companyId, after, ct));
        mobile.MapGet("/{assignmentId:guid}", (Guid tenantId, Guid companyId, Guid assignmentId,
            IMobileOrders service, CancellationToken ct) => service.Detail(tenantId, companyId, assignmentId, ct));
        mobile.MapGet("/{assignmentId:guid}/labels-v1", (Guid tenantId, Guid companyId, Guid assignmentId,
            IMobileOrders service, CancellationToken ct) => service.Labels(tenantId, companyId, assignmentId, ct));
        mobile.MapGet("/{assignmentId:guid}/labels-v2", async (Guid tenantId, Guid companyId, Guid assignmentId,
            HttpRequest request, IMobileOrders service, CancellationToken ct) =>
        {
            // Route matching accepts extra spellings, including a trailing slash. This read only
            // accepts the exact HTTPS target, even on a Development host or with an empty query.
            var target = $"/api/v1/tenants/{tenantId:D}/scheduling/companies/{companyId:D}/mobile-orders/{assignmentId:D}/labels-v2";
            if (!request.IsHttps || request.Method != "GET" ||
                request.HttpContext.Features.Get<IHttpRequestFeature>()?.RawTarget != target ||
                request.HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody is not false)
                return Results.NotFound();
            return Results.Ok(await service.Visit(tenantId, companyId, assignmentId, ct));
        });
        mobile.MapPost("/appointments/{appointmentId:guid}/employees/{employeeId:guid}", (Guid tenantId, Guid companyId,
            Guid appointmentId, Guid employeeId, ChangeMobileOrder input, IMobileOrders service, CancellationToken ct) =>
            service.Change(tenantId, companyId, appointmentId, employeeId, input, ct));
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
