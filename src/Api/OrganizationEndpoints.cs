using System.Text.Json.Serialization;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.AspNetCore.Builder;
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

        var company = organization.MapGroup("/companies/{companyId:guid}");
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
        company.MapPut("/members/{userId:guid}", (Guid tenantId, Guid companyId, Guid userId,
            AccessInput body, IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SetAccess(companyId, userId, true), ct));
        company.MapDelete("/members/{userId:guid}", (Guid tenantId, Guid companyId, Guid userId,
            [FromBody] AccessInput body, IOrganizations service, CancellationToken ct) =>
            service.ChangeOrganization(tenantId, body.Revision, new SetAccess(companyId, userId, false), ct));
    }
}
