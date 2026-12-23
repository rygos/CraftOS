using System.Text.Json.Serialization;
using CraftOS.Identity.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AuthorizeDevice(Guid RequestId, [property: JsonRequired] long Revision, byte[]? PublicKey, byte[]? Signature);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RevokeDevice(Guid RequestId, [property: JsonRequired] long Revision);

public static class OfflineEndpoints
{
    public static void MapOfflineEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var access = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/identity/companies/{companyId:guid}/offline-access")
            .WithTags("Identity").WithMetadata(new AccountAccess());
        access.MapGet("", (Guid tenantId, Guid companyId, Guid? after, IOfflineAccess service, CancellationToken ct) =>
            service.Read(tenantId, companyId, after, ct));
        access.MapPost("/{deviceId:guid}/authorizations", (Guid tenantId, Guid companyId, Guid deviceId,
            AuthorizeDevice input, IOfflineAccess service, CancellationToken ct) =>
            service.Issue(tenantId, companyId, deviceId,
                new DeviceAuthorization(input.RequestId, input.Revision, input.PublicKey, input.Signature), ct));
        access.MapPost("/{deviceId:guid}/revocations", (Guid tenantId, Guid companyId, Guid deviceId,
            RevokeDevice input, IOfflineAccess service, CancellationToken ct) =>
            service.Revoke(tenantId, companyId, deviceId, input.RequestId, input.Revision, ct));
    }
}
