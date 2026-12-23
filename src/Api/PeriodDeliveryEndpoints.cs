using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class PeriodDeliveryEndpoints
{
    public static void MapPeriodDeliveries(this IEndpointRouteBuilder endpoints)
    {
        var route = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/time-tracking/companies/{companyId:guid}/handoffs")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(1024))
            .RequireRateLimiting("period-delivery").WithTags("TimeTracking");
        route.MapGet("/payroll", (Guid tenantId, Guid companyId, Guid? after, IPeriodDeliveries service,
            CancellationToken ct) => service.Payroll(tenantId, companyId, after, ct));
        route.MapGet("/projects", (Guid tenantId, Guid companyId, Guid? after, IPeriodDeliveries service,
            CancellationToken ct) => service.Projects(tenantId, companyId, after, ct));
        route.MapPost("/payroll/{id:guid}", (Guid tenantId, Guid companyId, Guid id, ReceivePeriod input,
            IPeriodDeliveries service, CancellationToken ct) => service.ReceivePayroll(tenantId, companyId, id, input, ct));
        route.MapPost("/projects/{id:guid}", (Guid tenantId, Guid companyId, Guid id, ReceivePeriod input,
            IPeriodDeliveries service, CancellationToken ct) => service.ReceiveProjects(tenantId, companyId, id, input, ct));
    }
}
