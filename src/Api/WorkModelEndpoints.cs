using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class WorkModelEndpoints
{
    public static void MapWorkModels(this IEndpointRouteBuilder endpoints)
    {
        var tenant = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(8192));
        var personnel = tenant.MapGroup("/personnel/companies/{companyId:guid}").WithTags("Personnel");
        var profiles = personnel.MapGroup("/work-models");
        profiles.MapGet("", (Guid tenantId, Guid companyId, IWorkModelDirectory directory, CancellationToken ct) =>
            directory.Models(tenantId, companyId, ct));
        profiles.MapPost("", (Guid tenantId, Guid companyId, WorkModelInput input, IWorkModelDirectory directory,
            CancellationToken ct) => directory.CreateModel(tenantId, companyId, input, ct));
        profiles.MapPost("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, ReviseWorkModel input,
            IWorkModelDirectory directory, CancellationToken ct) =>
            directory.ReviseModel(tenantId, companyId, id, input, ct));

        var assignments = personnel.MapGroup("/employees/{employeeId:guid}/work-assignments");
        assignments.MapGet("", (Guid tenantId, Guid companyId, Guid employeeId, IWorkModelDirectory directory,
            CancellationToken ct) => directory.Assignments(tenantId, companyId, employeeId, ct));
        assignments.MapPost("", (Guid tenantId, Guid companyId, Guid employeeId, WorkAssignmentInput input,
            IWorkModelDirectory directory, CancellationToken ct) =>
            directory.AssignModel(tenantId, companyId, employeeId, input, ct));
        assignments.MapPost("/{id:guid}", (Guid tenantId, Guid companyId, Guid employeeId, Guid id,
            ReviseWorkAssignment input, IWorkModelDirectory directory, CancellationToken ct) =>
            directory.ReviseAssignment(tenantId, companyId, employeeId, id, input, ct));
        assignments.MapPost("/{id:guid}/revoke", (Guid tenantId, Guid companyId, Guid employeeId, Guid id,
            RevokeWorkAssignment input, IWorkModelDirectory directory, CancellationToken ct) =>
            directory.RevokeAssignment(tenantId, companyId, employeeId, id, input, ct));

        tenant.MapGet("/time-tracking/companies/{companyId:guid}/me/work-days/{day}",
            (Guid tenantId, Guid companyId, DateOnly day, IOwnWorkDay service, CancellationToken ct) =>
                service.Evaluate(tenantId, companyId, day, ct)).WithTags("TimeTracking");

        var warnings = tenant.MapGroup("/time-tracking/companies/{companyId:guid}/work-warnings/{day}")
            .WithTags("TimeTracking");
        warnings.MapGet("", (Guid tenantId, Guid companyId, DateOnly day, string? after,
            IWorkWarnings service, CancellationToken ct) => service.Read(tenantId, companyId, day, after, ct));
        warnings.MapPost("/acknowledgements", async (Guid tenantId, Guid companyId, DateOnly day,
            AcknowledgeWarning input, IWorkWarnings service, CancellationToken ct) =>
        {
            var result = await service.Acknowledge(tenantId, companyId, day, input, ct);
            return Results.Json(result.Receipt, statusCode: result.Created ? 201 : 200);
        });
    }
}
