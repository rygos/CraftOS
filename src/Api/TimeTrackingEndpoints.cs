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
        MapPeriods(endpoints);
        var sheets = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/time-tracking/companies/{companyId:guid}/me/timesheets")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(65536)).WithTags("TimeTracking");
        sheets.MapGet("", (Guid tenantId, Guid companyId, Guid? before, IOwnTimesheets service, CancellationToken ct) =>
            service.List(tenantId, companyId, before, ct));
        sheets.MapGet("/{id}", (Guid tenantId, Guid companyId, Guid id, IOwnTimesheets service, CancellationToken ct) =>
            service.Read(tenantId, companyId, id, ct));
        sheets.MapGet("/{id}/corrections", (Guid tenantId, Guid companyId, Guid id, ITimeCorrections service,
            CancellationToken ct) => service.History(tenantId, companyId, id, ct));
        sheets.MapPost("/{id}/corrections", async (Guid tenantId, Guid companyId, Guid id, RequestCorrection input,
            ITimeCorrections service, CancellationToken ct) =>
        {
            var result = await service.Request(tenantId, companyId, id, input, ct);
            return Results.Json(result.Receipt, statusCode: result.Created ? 201 : 200);
        });
        sheets.MapPost("/{id}/corrections/{correctionId}/withdraw", async (Guid tenantId, Guid companyId, Guid id,
            Guid correctionId, WithdrawCorrection input, ITimeCorrections service, CancellationToken ct) =>
        {
            var result = await service.Withdraw(tenantId, companyId, id, correctionId, input, ct);
            return Results.Json(result.Receipt, statusCode: result.Created ? 201 : 200);
        });
        var review = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/time-tracking/companies/{companyId:guid}/corrections")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(4096)).WithTags("TimeTracking");
        review.MapGet("", (Guid tenantId, Guid companyId, Guid? after, ITimeCorrections service, CancellationToken ct) =>
            service.Queue(tenantId, companyId, after, ct));
        review.MapPost("/{id}/decision", async (Guid tenantId, Guid companyId, Guid id, DecideCorrection input,
            ITimeCorrections service, CancellationToken ct) =>
        {
            var result = await service.Decide(tenantId, companyId, id, input, ct);
            return Results.Json(result.Receipt, statusCode: result.Created ? 201 : 200);
        });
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

    private static void MapPeriods(IEndpointRouteBuilder endpoints)
    {
        var periods = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/time-tracking/companies/{companyId:guid}")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(4096)).WithTags("TimeTracking");
        periods.MapGet("/me/periods/{month}", (Guid tenantId, Guid companyId, string month, ITimePeriods service,
            CancellationToken ct) => service.Read(tenantId, companyId, month, ct));
        periods.MapPost("/me/periods/{month}", async (Guid tenantId, Guid companyId, string month, SubmitPeriod input,
            ITimePeriods service, CancellationToken ct) =>
        {
            var result = await service.Submit(tenantId, companyId, month, input, ct);
            return Results.Json(result.Receipt, statusCode: result.Created ? 201 : 200);
        });
        periods.MapPost("/me/periods/{id}/withdraw", async (Guid tenantId, Guid companyId, Guid id, WithdrawPeriod input,
            ITimePeriods service, CancellationToken ct) =>
        {
            var result = await service.Withdraw(tenantId, companyId, id, input, ct);
            return Results.Json(result.Receipt, statusCode: result.Created ? 201 : 200);
        });
        periods.MapGet("/periods", (Guid tenantId, Guid companyId, Guid? after, ITimePeriods service,
            CancellationToken ct) => service.Queue(tenantId, companyId, after, ct));
        periods.MapPost("/periods/{id}/decision", async (Guid tenantId, Guid companyId, Guid id, DecidePeriod input,
            ITimePeriods service, CancellationToken ct) =>
        {
            var result = await service.Decide(tenantId, companyId, id, input, ct);
            return Results.Json(result.Receipt, statusCode: result.Created ? 201 : 200);
        });
    }
}
