using System.Text.Json.Serialization;
using CraftOS.Identity.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DisclosureInput(string? Scope, string? Password, string? Code);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ErasureInput(string? Scope, string? Ticket, [property: JsonRequired] bool Confirm);

public static class PrivacyEndpoints
{
    public static void MapPrivacy(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/privacy")
            .WithTags("Identity").WithMetadata(new AccountAccess());
        group.MapPost("/disclose", (Guid tenantId, DisclosureInput input, IPrivacy service, CancellationToken ct) =>
            service.Disclose(tenantId, input.Scope, input.Password, input.Code, ct)).RequireRateLimiting("privacy-proof");
        group.MapPost("/erase", (Guid tenantId, ErasureInput input, IPrivacy service, CancellationToken ct) =>
            service.Erase(tenantId, input.Scope, input.Ticket, input.Confirm, ct)).RequireRateLimiting("privacy-confirm");
    }
}
