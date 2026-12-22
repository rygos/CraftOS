using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class TimeTrackingEndpoints
{
    public static void MapOwnTimesheets(this IEndpointRouteBuilder endpoints)
    {
        var sheets = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/time-tracking/companies/{companyId:guid}/me/timesheets")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(65536)).WithTags("TimeTracking");
        sheets.MapGet("", (Guid tenantId, Guid companyId, Guid? before, IOwnTimesheets service, CancellationToken ct) =>
            service.List(tenantId, companyId, before, ct));
        sheets.MapGet("/{id}", (Guid tenantId, Guid companyId, Guid id, IOwnTimesheets service, CancellationToken ct) =>
            service.Read(tenantId, companyId, id, ct));
        sheets.MapGet("/{id}/activities", (Guid tenantId, Guid companyId, Guid id, Guid customerId, Guid projectId,
            IOwnAllocations service, CancellationToken ct) =>
            service.Choices(tenantId, companyId, id, customerId, projectId, ct));
        sheets.MapGet("/{id}/allocations", (Guid tenantId, Guid companyId, Guid id, IOwnAllocations service,
            CancellationToken ct) => service.Allocations(tenantId, companyId, id, ct));
        sheets.MapPost("/{id}/allocations", async (Guid tenantId, Guid companyId, Guid id, AllocateTime input,
            IOwnAllocations service, CancellationToken ct) =>
        {
            var result = await service.Allocate(tenantId, companyId, id, input, ct);
            return Results.Json(result.Receipt, statusCode: result.Created ? 201 : 200);
        });
        sheets.MapPost("", async (Guid tenantId, Guid companyId, RecordOwnTime input,
            IOwnTimesheets service, CancellationToken ct) =>
        {
            var result = await service.Record(tenantId, companyId, input, ct);
            if (!result.Created) return Results.Ok(result.Sheet);
            return Results.Created(
                $"/api/v1/tenants/{tenantId}/time-tracking/companies/{companyId}/me/timesheets/{result.Sheet.Id}",
                result.Sheet);
        });
    }
}
