using System.Text.Json.Serialization;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using static CraftOS.Tenancy.Contracts.V1.OrganizationChange;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GroupInput(long Revision, string? Name);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompanyInput(long Revision, string? Name, Guid? GroupId, string? LegalForm, string? Seat)
{
    internal SaveCompany Command(Guid? id) => new(id, Name, GroupId, LegalForm, Seat);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BranchInput(long Revision, string? Code, string? Name);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AccessInput(long Revision);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DepartmentInput(long Revision, string? Name, Guid? BranchId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TeamInput(long Revision, string? Name, Guid? DepartmentId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FieldRightsInput(long Revision, string? LegalForm, string? Seat);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FieldEditInput(long Revision, string? Value);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompanySearchInput(string? Query, Guid? After);

internal static class OrganizationEndpoints
{
    internal static void MapOrganization(this RouteGroupBuilder tenants)
    {
        var organization = tenants.MapGroup("/{tenantId:guid}/organization");
        organization.MapGet("", (Guid tenantId, IOrganizations service, CancellationToken ct) =>
            service.ReadOrganization(tenantId, null, ct));
        organization.MapPost("/groups", (Guid tenantId, GroupInput body, IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SaveGroup(null, body.Name), ct));
        organization.MapPut("/groups/{groupId:guid}", (Guid tenantId, Guid groupId, GroupInput body,
            IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SaveGroup(groupId, body.Name), ct));
        organization.MapPost("/companies", (Guid tenantId, CompanyInput body, IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, body.Command(null), ct));

        organization.MapPost("/search", (Guid tenantId, CompanySearchInput input, IOrganizations service, CancellationToken ct) =>
            service.Search(tenantId, input.Query, input.After, ct));

        var company = organization.MapGroup("/companies/{companyId:guid}");
        company.MapGet("/export", async (Guid tenantId, Guid companyId, IOrganizations service, CancellationToken ct) =>
            Results.Bytes(await service.Export(tenantId, companyId, ct), "application/json", $"gesellschaft-{companyId:D}.json"))
            .Produces<CompanyRow>();
        company.MapPut("/fields/{field}", (Guid tenantId, Guid companyId, string field, FieldEditInput input,
            IOrganizations service, CancellationToken ct) =>
            service.EditField(tenantId, companyId, input.Revision, field, input.Value, ct));
        company.MapPut("/members/{userId:guid}/fields", (Guid tenantId, Guid companyId, Guid userId,
            FieldRightsInput input, IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, input.Revision,
                new SetFields(companyId, userId, input.LegalForm, input.Seat), ct));
        company.MapGet("", (Guid tenantId, Guid companyId, IOrganizations service, CancellationToken ct) =>
            service.ReadOrganization(tenantId, companyId, ct));
        company.MapPut("", (Guid tenantId, Guid companyId, CompanyInput body, IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, body.Command(companyId), ct));
        company.MapPost("/branches", (Guid tenantId, Guid companyId, BranchInput body,
            IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SaveBranch(companyId, null, body.Code, body.Name), ct));
        company.MapPut("/branches/{branchId:guid}", (Guid tenantId, Guid companyId, Guid branchId, BranchInput body,
            IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SaveBranch(companyId, branchId, body.Code, body.Name), ct));
        company.MapPost("/departments", (Guid tenantId, Guid companyId, DepartmentInput body,
            IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SaveDepartment(companyId, null, body.Name, body.BranchId), ct));
        company.MapPut("/departments/{departmentId:guid}", (Guid tenantId, Guid companyId, Guid departmentId,
            DepartmentInput body, IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SaveDepartment(companyId, departmentId, body.Name, body.BranchId), ct));
        company.MapPost("/teams", (Guid tenantId, Guid companyId, TeamInput body,
            IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SaveTeam(companyId, null, body.Name, body.DepartmentId), ct));
        company.MapPut("/teams/{teamId:guid}", (Guid tenantId, Guid companyId, Guid teamId,
            TeamInput body, IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SaveTeam(companyId, teamId, body.Name, body.DepartmentId), ct));
        company.MapPut("/members/{userId:guid}", (Guid tenantId, Guid companyId, Guid userId,
            AccessInput body, IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SetAccess(companyId, userId, true), ct));
        company.MapDelete("/members/{userId:guid}", (Guid tenantId, Guid companyId, Guid userId,
            [FromBody] AccessInput body, IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SetAccess(companyId, userId, false), ct));
    }
}
