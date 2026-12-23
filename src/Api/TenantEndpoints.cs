using System.Text.Json.Serialization;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateTenant(Guid RequestId, string? Name);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RenameTenant(long Revision, string? Name);

public sealed record WorkspaceAccess(bool Customers, bool Pipeline, bool Catalog, bool Documents,
    bool Templates, bool Costs, bool Quotes, bool Projects, bool Orders, bool CostSources, bool Invoices, bool Suppliers,
    bool Staff, bool Calendar, bool Board, bool Resources, bool Purchases, bool Stock)
{
    public bool OwnTimes { get; init; }
    public bool PayrollPeriods { get; init; }
    public bool ProjectPeriods { get; init; }
}

public interface IWorkspaceNavigation
{
    Task<WorkspaceAccess> Read(Guid tenantId, CancellationToken ct);
}

public static class TenantEndpoints
{
    public static void MapTenantEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/tenants").WithTags("Tenancy").WithMetadata(new AccountAccess());
        group.MapOrganization();
        group.MapGet("", (ITenants tenants, CancellationToken ct) => tenants.List(ct));
        group.MapGet("/choices", (Guid? after, ITenants tenants, CancellationToken ct) => tenants.Choices(after, ct));
        group.MapGet("/{id:guid}/workspace", (Guid id, IWorkspaceNavigation navigation, CancellationToken ct) =>
            navigation.Read(id, ct));
        group.MapPost("", async (CreateTenant body, ITenants tenants, CancellationToken ct) =>
        {
            var tenant = await tenants.Create(body.RequestId, body.Name, ct);
            return TypedResults.Created($"/api/v1/tenants/{tenant.Id}", tenant);
        });
        group.MapGet("/{id:guid}", (Guid id, ITenants tenants, CancellationToken ct) => tenants.Read(id, ct)).WithMetadata(new TenantTokenRead());
        group.MapPut("/{id:guid}", (Guid id, RenameTenant body, ITenants tenants, CancellationToken ct) =>
            tenants.Rename(id, body.Revision, body.Name, ct));
        group.MapPut("/{id:guid}/members/{userId:guid}", (Guid id, Guid userId, long revision, ITenants tenants, CancellationToken ct) =>
            tenants.SetMember(id, revision, userId, true, ct));
        group.MapDelete("/{id:guid}/members/{userId:guid}", (Guid id, Guid userId, long revision, ITenants tenants, CancellationToken ct) =>
            tenants.SetMember(id, revision, userId, false, ct));
    }
}

public sealed class AccountAccess;
