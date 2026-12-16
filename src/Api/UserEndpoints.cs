using System.Text.Json.Serialization;
using CraftOS.Identity.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateUser(string? Handle, string? DisplayName);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EditUser(long Revision, string? DisplayName, bool? Enabled);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EditProfile(long Revision, string? DisplayName, string? Theme, string? Density);

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/users").WithTags("Identity").WithMetadata(new AccountAccess());
        group.MapGet("/me", (IUsers users, CancellationToken ct) => users.ReadProfile(ct));
        group.MapPut("/me", (EditProfile body, IUsers users, CancellationToken ct) =>
            users.UpdateProfile(body.Revision, body.DisplayName, body.Theme, body.Density, ct));
        group.MapGet("", (string? search, int? offset, IUsers users, CancellationToken ct) => users.List(search, offset, ct));
        group.MapPost("", async (CreateUser body, IUsers users, CancellationToken ct) =>
        {
            var account = await users.Create(body.Handle, body.DisplayName, ct);
            return TypedResults.Created($"/api/v1/users/{account.Id}", account);
        });
        group.MapPut("/{userId:guid}", (Guid userId, EditUser body, IUsers users, CancellationToken ct) =>
            users.Update(userId, body.Revision, body.DisplayName, body.Enabled, ct));
    }
}
