using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CraftOS.Api;
using CraftOS.Context;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CraftOS.Host;

internal sealed class RoleAdministration(ITenants tenants) : IRoleAdministration
{
    public Task<T> WithDirectory<T>(Guid tenantId, Func<IReadOnlyDictionary<Guid, Guid>, Task<T>> action, CancellationToken ct) =>
        tenants.WithMemberDirectory(tenantId, action, ct);
}

// One verified principal per request. Local manifests are restricted to Development loopback.
internal sealed class RequestActor(IAccountRegistry registry, ISignIn login, IPermissionReader permissions) : ITenantActor, ILoginActor
{
    private sealed record Entry(Guid Id, string Digest, DateTimeOffset Expires, bool CanManageUsers);
    private Entry[] accounts = [];
    public Guid UserId { get; private set; }
    public bool EnrollmentOnly { get; private set; }
    public bool CanCreate => UserId != Guid.Empty && !EnrollmentOnly && Kind != AccessKind.ApiToken;
    public Guid? TokenMembershipId { get; private set; }
    public AccessKind Kind { get; private set; }
    public Guid AccessId { get; private set; }
    public string? AccessDigest { get; private set; }
    public Guid? TokenTenantId { get; private set; }
    public bool CanManageUsers { get; private set; }

    public async Task<TenantPermissions> Permissions(Guid tenantId, Guid membershipId, CancellationToken ct)
    {
        if (Kind == AccessKind.ApiToken) return new(false, false);
        var grants = await permissions.Effective(UserId, tenantId, membershipId, ct);
        return new(grants.Contains(PermissionNames.RenameTenant), grants.Contains(PermissionNames.EditGroups));
    }

    // Only the already verified loopback Development manifest can use this path.
    // A missing principal, expired manifest entry or suspended account is not a session.
    public async Task CheckDevelopmentAccount(CancellationToken ct)
    {
        var entry = accounts.SingleOrDefault(a => a.Id == UserId && a.Id != Guid.Empty);
        if (Kind != AccessKind.Development || entry is null ||
            !await registry.IsEnabled(UserId, UserId, ct) || entry.Expires <= DateTimeOffset.UtcNow)
            throw new AccountException(AccountError.Unauthorized);
    }

    public Task<bool> IsKnownAccount(Guid id, CancellationToken ct)
    {
        if (accounts.Any(a => a.Id == id && a.Expires <= DateTimeOffset.UtcNow))
            return Task.FromResult(false);
        return registry.IsEnabled(UserId, id, ct);
    }

    public async Task<bool> Authenticate(HttpContext context, string? path)
    {
        var header = context.Request.Headers.Authorization.ToString();
        if (header.Length == 74 && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var principal = await login.Authenticate(header[7..], context.RequestAborted);
            if (principal is null) return false;
            UserId = principal.UserId;
            CanManageUsers = principal.CanManageUsers;
            EnrollmentOnly = principal.EnrollmentOnly;
            Kind = principal.Kind;
            AccessId = principal.AccessId;
            AccessDigest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(header[7..])));
            TokenTenantId = principal.TenantId;
            TokenMembershipId = principal.MembershipId;
            return true;
        }
        if (string.IsNullOrWhiteSpace(path) || context.Connection.RemoteIpAddress is not { } address || !IPAddress.IsLoopback(address))
            return false;
        if (header.Length != 71 || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(header[7..]));
        try
        {
            await using var file = File.OpenRead(path);
            if (file.Length > 4096) return false;
            accounts = await JsonSerializer.DeserializeAsync<Entry[]>(file, JsonSerializerOptions.Web, context.RequestAborted) ?? [];
            if (accounts.Length != 2 || accounts.Any(a => a is null || a.Id == Guid.Empty || a.Digest?.Length != 64)
                || accounts[0].Id == accounts[1].Id) return false;
            foreach (var account in accounts)
            {
                if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(account.Digest))) continue;
                if (UserId != Guid.Empty || account.Expires <= DateTimeOffset.UtcNow) return false;
                UserId = account.Id;
                CanManageUsers = account.CanManageUsers;
            }
            if (UserId == Guid.Empty) return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException or ArgumentException)
        {
            return false;
        }
        return await registry.AcceptDevelopmentAccount(UserId, accounts.Select(a => a.Id).ToArray(), context.RequestAborted);
    }
}

internal static class LocalTenantAccess
{
    private static async Task Denied(HttpContext context, RequestActor actor, Refusal reason)
    {
        context.Response.StatusCode = 403;
        if (actor.UserId == Guid.Empty) return;
        try
        {
            await context.RequestServices.GetRequiredService<IIdentityAudit>().Refused(reason, context.RequestAborted);
        }
        catch (Exception e) when (e is NpgsqlException or DbUpdateException or TimeoutException)
        {
            context.Response.StatusCode = 503;
        }
    }

    public static void UseTenantAccess(this WebApplication app)
    {
        var path = app.Environment.IsDevelopment() ? app.Configuration["CRAFTOS_DEV_ACCOUNTS"] : null;
        app.Use(async (context, next) =>
        {
            var endpoint = context.GetEndpoint();
            var publicLogin = endpoint?.Metadata.GetMetadata<PublicSignIn>() is not null;
            if (!publicLogin && endpoint?.Metadata.GetMetadata<AccountAccess>() is null)
            {
                await next(context);
                return;
            }
            context.Response.Headers.CacheControl = "no-store";
            var local = app.Environment.IsDevelopment() && context.Connection.RemoteIpAddress is { } address
                && IPAddress.IsLoopback(address);
            if ((!context.Request.IsHttps && !local) ||
                endpoint?.Metadata.GetMetadata<IdentityReturn>() is null &&
                    endpoint?.Metadata.GetMetadata<IdsReturn>() is null &&
                    string.Equals(context.Request.Headers["Sec-Fetch-Site"], "cross-site", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = !context.Request.IsHttps && !local ? 401 : 403;
                return;
            }
            var actor = context.RequestServices.GetRequiredService<RequestActor>();
            try
            {
                if (!publicLogin && !await actor.Authenticate(context, path))
                {
                    context.Response.Headers.WWWAuthenticate = "Bearer";
                    context.Response.StatusCode = 401;
                    return;
                }
                var network = context.RequestServices.GetRequiredService<INetworkPolicy>();
                if (!await network.Admits(context.Connection.RemoteIpAddress?.ToString(), context.RequestAborted))
                {
                    await Denied(context, actor, Refusal.Network);
                    return;
                }
                if (actor.EnrollmentOnly && endpoint?.Metadata.GetMetadata<EnrollmentAccess>() is null &&
                    !(endpoint?.Metadata.GetMetadata<EnrollmentLogout>() is not null &&
                      Guid.TryParse(context.Request.RouteValues["sessionId"]?.ToString(), out var session) &&
                      session == actor.AccessId))
                {
                    await Denied(context, actor, Refusal.Authorization);
                    return;
                }
                if (actor.Kind == AccessKind.ApiToken &&
                    (endpoint?.Metadata.GetMetadata<TenantTokenRead>() is null ||
                     !HttpMethods.IsGet(context.Request.Method) ||
                     !Guid.TryParse(context.Request.RouteValues["id"]?.ToString(), out var id) ||
                     actor.TokenTenantId != id || actor.TokenMembershipId is null))
                {
                    await Denied(context, actor, Refusal.TokenScope);
                    return;
                }
                await next(context);
            }
            catch (AccountException e) when (!context.Response.HasStarted)
            {
                if (e.Error == AccountError.Forbidden)
                {
                    await Denied(context, actor, Refusal.Authorization);
                    return;
                }
                context.Response.StatusCode = e.Error switch
                {
                    AccountError.Unauthorized => 401,
                    AccountError.Invalid => 400, AccountError.NotFound => 404, AccountError.Conflict => 409,
                    _ => 403
                };
            }
            catch (ModuleException e) when (!context.Response.HasStarted)
            {
                if (e.Failure == Failure.Forbidden)
                {
                    await Denied(context, actor, Refusal.Authorization);
                    return;
                }
                context.Response.StatusCode = e.Failure switch
                {
                    Failure.Invalid => 400, Failure.NotFound => 404, Failure.Conflict => 409,
                    Failure.Unavailable => 503, _ => 403
                };
            }
            catch (CustomerException e) when (!context.Response.HasStarted)
            {
                if (e.Error == CustomerError.Forbidden)
                {
                    await Denied(context, actor, Refusal.Authorization);
                    return;
                }
                context.Response.StatusCode = e.Error switch
                {
                    CustomerError.Invalid => 400, CustomerError.NotFound => 404, CustomerError.Conflict => 409,
                    CustomerError.Unavailable => 503,
                    _ => 403
                };
            }
            catch (TenantException e) when (!context.Response.HasStarted)
            {
                if (e.Reason == Reason.Forbidden)
                {
                    await Denied(context, actor, Refusal.Authorization);
                    return;
                }
                context.Response.StatusCode = e.Reason switch
                {
                    Reason.Invalid => 400, Reason.NotFound => 404, Reason.Conflict => 409, _ => 403
                };
            }
            catch (BadHttpRequestException e) when (!context.Response.HasStarted)
            {
                context.Response.StatusCode = e.StatusCode;
            }
            catch (Exception e) when (!context.Response.HasStarted && e is NpgsqlException or DbUpdateException or TimeoutException)
            {
                context.Response.StatusCode = 503;
            }
        });
    }
}
