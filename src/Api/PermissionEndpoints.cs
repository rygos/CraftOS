using System.Text.Json.Serialization;
using CraftOS.Identity.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RoleInput(long Revision, string? Name, string[]? Permissions);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AssignmentInput(long Revision, Guid MembershipId, Guid[]? RoleIds, string[]? Allow, string[]? Deny);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NetworkInput(long Revision, string[]? Allow, string[]? Deny);

public static class PermissionEndpoints
{
    public static void MapPermissionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var identity = endpoints.MapGroup("/api/v1").WithTags("Identity").WithMetadata(new AccountAccess());
        var permissions = identity.MapGroup("/tenants/{tenantId:guid}/permissions");
        permissions.MapGet("", (Guid tenantId, IPermissions service, CancellationToken ct) => service.Read(tenantId, ct));
        permissions.MapPost("/roles", (Guid tenantId, RoleInput input, IPermissions service, CancellationToken ct) =>
            service.SaveRole(tenantId, input.Revision, null, input.Name, input.Permissions, ct));
        permissions.MapPut("/roles/{roleId:guid}", (Guid tenantId, Guid roleId, RoleInput input, IPermissions service, CancellationToken ct) =>
            service.SaveRole(tenantId, input.Revision, roleId, input.Name, input.Permissions, ct));
        permissions.MapPut("/members/{userId:guid}", (Guid tenantId, Guid userId, AssignmentInput input,
            IPermissions service, CancellationToken ct) =>
            service.Assign(tenantId, input.Revision, userId, input.MembershipId, input.RoleIds, input.Allow, input.Deny, ct));

        identity.MapGet("/network-policy", (INetworkPolicy service, CancellationToken ct) => service.Read(ct));
        identity.MapPut("/network-policy", (HttpContext context, NetworkInput input, INetworkPolicy service, CancellationToken ct) =>
            service.Save(context.Connection.RemoteIpAddress?.ToString(), input.Revision, input.Allow, input.Deny, ct));
    }
}
