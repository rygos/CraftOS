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
        var company = staff.MapGroup("/companies/{companyId:guid}");
        var types = company.MapGroup("/qualification-types");
        types.MapGet("", (Guid tenantId, Guid companyId, IQualificationDirectory directory, CancellationToken ct) =>
            directory.Types(tenantId, companyId, ct));
        types.MapPost("", (Guid tenantId, Guid companyId, NewQualificationType input,
            IQualificationDirectory directory, CancellationToken ct) => directory.CreateType(tenantId, companyId, input, ct));
        types.MapPost("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, ReviseQualificationType input,
            IQualificationDirectory directory, CancellationToken ct) => directory.ReviseType(tenantId, companyId, id, input, ct));
        var employees = company.MapGroup("/employees");
        var absences = employees.MapGroup("/{employeeId:guid}/absences");
        absences.MapGet("", (Guid tenantId, Guid companyId, Guid employeeId, IAbsenceDirectory directory,
            CancellationToken ct) => directory.Absences(tenantId, companyId, employeeId, ct));
        absences.MapPost("", (Guid tenantId, Guid companyId, Guid employeeId, AbsenceInput input,
            IAbsenceDirectory directory, CancellationToken ct) =>
            directory.Record(tenantId, companyId, employeeId, input, ct));
        absences.MapPost("/{id:guid}", (Guid tenantId, Guid companyId, Guid employeeId, Guid id, CorrectAbsence input,
            IAbsenceDirectory directory, CancellationToken ct) =>
            directory.Correct(tenantId, companyId, employeeId, id, input, ct));
        absences.MapPost("/{id:guid}/revoke", (Guid tenantId, Guid companyId, Guid employeeId, Guid id,
            RevokeAbsence input, IAbsenceDirectory directory, CancellationToken ct) =>
            directory.Revoke(tenantId, companyId, employeeId, id, input, ct));
        var records = employees.MapGroup("/{employeeId:guid}/qualifications");
        records.MapGet("", (Guid tenantId, Guid companyId, Guid employeeId,
            IQualificationDirectory directory, CancellationToken ct) => directory.History(tenantId, companyId, employeeId, ct));
        records.MapPost("", (Guid tenantId, Guid companyId, Guid employeeId, AssignQualification input,
            IQualificationDirectory directory, CancellationToken ct) =>
            directory.Assign(tenantId, companyId, employeeId, input, ct));
        records.MapPost("/{id:guid}", (Guid tenantId, Guid companyId, Guid employeeId, Guid id,
            CorrectQualification input, IQualificationDirectory directory, CancellationToken ct) =>
            directory.Correct(tenantId, companyId, employeeId, id, input, ct));
        records.MapPost("/{id:guid}/revoke", (Guid tenantId, Guid companyId, Guid employeeId, Guid id,
            RevokeQualification input, IQualificationDirectory directory, CancellationToken ct) =>
            directory.Revoke(tenantId, companyId, employeeId, id, input, ct));
        employees.MapGet("", (Guid tenantId, Guid companyId, string? term, bool? active, Guid? after,
            IEmployeeDirectory directory, CancellationToken ct) =>
            directory.List(tenantId, companyId, term, active, after, ct));
        employees.MapPost("", (Guid tenantId, Guid companyId, RegisterEmployee input,
            IEmployeeDirectory directory, CancellationToken ct) => directory.Register(tenantId, companyId, input, ct));
        employees.MapPost("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, ReviseEmployee input,
            IEmployeeDirectory directory, CancellationToken ct) => directory.Revise(tenantId, companyId, id, input, ct));
    }
}
