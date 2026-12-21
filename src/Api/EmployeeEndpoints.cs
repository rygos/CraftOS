using CraftOS.HumanResources.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class EmployeeEndpoints
{
    public static void MapEmployees(this IEndpointRouteBuilder endpoints)
    {
        var staff = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/personnel")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(8192)).WithTags("Personnel");
        staff.MapGet("/access", (Guid tenantId, IEmployeeDirectory directory, CancellationToken ct) =>
            directory.Access(tenantId, ct));
        var employees = staff.MapGroup("/companies/{companyId:guid}/employees");
        employees.MapGet("", (Guid tenantId, Guid companyId, string? term, bool? active, Guid? after,
            IEmployeeDirectory directory, CancellationToken ct) =>
            directory.List(tenantId, companyId, term, active, after, ct));
        employees.MapPost("", (Guid tenantId, Guid companyId, RegisterEmployee input,
            IEmployeeDirectory directory, CancellationToken ct) => directory.Register(tenantId, companyId, input, ct));
        employees.MapPost("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, ReviseEmployee input,
            IEmployeeDirectory directory, CancellationToken ct) => directory.Revise(tenantId, companyId, id, input, ct));
    }
}
