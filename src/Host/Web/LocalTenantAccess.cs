using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CraftOS.Api;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CraftOS.Host;

// Development-only identity adapter. The normal host has no bootstrap identity.
internal sealed class LocalTenantActor : ITenantActor
{
    private sealed record Entry(Guid Id, string Digest, DateTimeOffset Expires);
    private Entry[] accounts = [];
    public Guid UserId { get; private set; }
    public bool CanCreate => UserId != Guid.Empty;
    public bool IsKnownAccount(Guid id) => accounts.Any(a => a.Id == id && a.Expires > DateTimeOffset.UtcNow);

    public async Task<bool> Authenticate(HttpContext context, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || context.Connection.RemoteIpAddress is not { } address || !IPAddress.IsLoopback(address))
            return false;
        var header = context.Request.Headers.Authorization.ToString();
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
            }
            return UserId != Guid.Empty;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException or ArgumentException)
        {
            return false;
        }
    }
}

internal static class LocalTenantAccess
{
    public static void UseTenantAccess(this WebApplication app)
    {
        var path = app.Environment.IsDevelopment() ? app.Configuration["CRAFTOS_DEV_ACCOUNTS"] : null;
        app.Use(async (context, next) =>
        {
            if (context.GetEndpoint()?.Metadata.GetMetadata<TenantAccess>() is null)
            {
                await next(context);
                return;
            }
            context.Response.Headers.CacheControl = "no-store";
            var actor = context.RequestServices.GetRequiredService<LocalTenantActor>();
            if (!await actor.Authenticate(context, path))
            {
                context.Response.Headers.WWWAuthenticate = "Bearer";
                context.Response.StatusCode = 401;
                return;
            }
            try { await next(context); }
            catch (TenantException e) when (!context.Response.HasStarted)
            {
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
