using System.Text.Json;
using System.Text.Json.Serialization;
using CraftOS.Identity.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PasswordCheck(string? Password);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FactorCheck(string? Password, string? Code);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConfirmTotp(string? State, string? Code);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecoverInput(string? Handle, string? Password, string? RecoveryCode);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegisterPasskey(string? State, JsonElement Credential, string? Label, string? Password, string? Code);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProvePasskey(string? State, JsonElement Credential, string? Device, string? Code);

public sealed class EnrollmentAccess;

public static class FactorEndpoints
{
    private static string Origin(HttpContext context) => context.Request.Headers.Origin.ToString();

    public static void MapFactorEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var signIn = endpoints.MapGroup("/api/v1/auth").WithTags("Identity")
            .WithMetadata(new PublicSignIn()).RequireRateLimiting("factor-sign-in");
        signIn.MapPost("/recover", async (RecoverInput input, IFactors service, CancellationToken ct) =>
        {
            await service.Recover(input.Handle, input.Password, input.RecoveryCode, ct);
            return TypedResults.NoContent();
        });
        signIn.MapPost("/passkeys/start", (HttpContext context, IFactors service) => service.StartAssertion(Origin(context)));
        signIn.MapPost("/passkeys/finish", (HttpContext context, ProvePasskey input, IFactors service, CancellationToken ct) =>
            service.Authenticate(Origin(context), input.State, input.Credential, input.Device, input.Code, ct));

        var personal = endpoints.MapGroup("/api/v1/factors").WithTags("Identity").WithMetadata(new AccountAccess());
        personal.MapGet("", (IFactors service, CancellationToken ct) => service.Read(ct)).WithMetadata(new EnrollmentAccess());
        var change = personal.MapGroup("").RequireRateLimiting("factor-change");
        change.MapPost("/totp/start", (PasswordCheck input, IFactors service, CancellationToken ct) =>
            service.StartTotp(input.Password, ct)).WithMetadata(new EnrollmentAccess());
        change.MapPost("/totp/enable", (ConfirmTotp input, IFactors service, CancellationToken ct) =>
            service.EnableTotp(input.State, input.Code, ct)).WithMetadata(new EnrollmentAccess());
        change.MapPost("/totp/disable", async (FactorCheck input, IFactors service, CancellationToken ct) =>
        {
            await service.DisableTotp(input.Password, input.Code, ct);
            return TypedResults.NoContent();
        });
        change.MapPost("/passkeys/start", (HttpContext context, IFactors service, CancellationToken ct) =>
            service.StartRegistration(Origin(context), ct));
        change.MapPost("/passkeys", async (HttpContext context, RegisterPasskey input, IFactors service, CancellationToken ct) =>
        {
            await service.Register(Origin(context), input.State, input.Credential, input.Label, input.Password, input.Code, ct);
            return TypedResults.NoContent();
        });
        change.MapPost("/passkeys/{id:guid}/remove", async (Guid id, FactorCheck input, IFactors service, CancellationToken ct) =>
        {
            await service.RemovePasskey(id, input.Password, input.Code, ct);
            return TypedResults.NoContent();
        });
    }
}
