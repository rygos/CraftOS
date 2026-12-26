using System.Text.Json.Serialization;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SignInInput
{
    public string? Handle { get; init; }
    public string? Code { get; init; }
    public string? Password { get; init; }
    public string? Device { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ActivateInput
{
    public string? Code { get; init; }
    public string? Password { get; init; }
    public string? Device { get; init; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateApiToken(string? Name, int Hours);

public sealed class EnrollmentLogout;
public sealed class PublicSignIn;
public sealed class TenantTokenRead;

public static class SessionEndpoints
{
    public static void MapSessionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var signIn = endpoints.MapGroup("/api/v1/auth").WithTags("Identity")
            .WithMetadata(new PublicSignIn()).RequireRateLimiting("sign-in");
        signIn.MapPost("/activate", (ActivateInput input, ISignIn service, CancellationToken ct) =>
            service.Activate(input.Code, input.Password, input.Device, ct));
        signIn.MapPost("/login", (SignInInput input, ISignIn service, CancellationToken ct) =>
            service.SignIn(input.Handle, input.Password, input.Device, input.Code, ct));

        var identity = endpoints.MapGroup("/api/v1").WithTags("Identity").WithMetadata(new AccountAccess());
        identity.MapPost("/users/{userId:guid}/activation", (Guid userId, ISessions sessions, CancellationToken ct) =>
            sessions.IssueActivation(userId, ct));
        identity.MapGet("/sessions", (ISessions sessions, CancellationToken ct) => sessions.List(ct));
        identity.MapPost("/sessions/renew", (ISessions sessions, CancellationToken ct) => sessions.Renew(ct));
        identity.MapDelete("/sessions/{sessionId:guid}", async (Guid sessionId, ISessions sessions, CancellationToken ct) =>
        {
            await sessions.Revoke(sessionId, ct);
            return TypedResults.NoContent();
        }).WithMetadata(new EnrollmentLogout());

        var tokens = identity.MapGroup("/tenants/{tenantId:guid}/tokens");
        tokens.MapGet("", async (Guid tenantId, ITenants tenants, ISessions sessions, CancellationToken ct) =>
            await sessions.ListTokens(tenantId, await tenants.MembershipId(tenantId, ct), ct));
        tokens.MapPost("", async (Guid tenantId, CreateApiToken input, ITenants tenants, ISessions sessions, CancellationToken ct) =>
            await sessions.IssueToken(tenantId, await tenants.MembershipId(tenantId, ct), input.Name, input.Hours, ct));
        tokens.MapPost("/{tokenId:guid}/rotate", async (Guid tenantId, Guid tokenId, ITenants tenants,
            ISessions sessions, CancellationToken ct) =>
            await sessions.RotateToken(tenantId, await tenants.MembershipId(tenantId, ct), tokenId, ct));
        tokens.MapDelete("/{tokenId:guid}", async (Guid tenantId, Guid tokenId, ITenants tenants,
            ISessions sessions, CancellationToken ct) =>
        {
            await sessions.RevokeToken(tenantId, await tenants.MembershipId(tenantId, ct), tokenId, ct);
            return TypedResults.NoContent();
        });
    }
}
