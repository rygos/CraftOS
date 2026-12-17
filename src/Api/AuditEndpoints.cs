using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public sealed record AuditEntry(DateTime OccurredAt, Guid ActorId, Guid? TargetId, Guid? CompanyId,
    string Action, string Outcome, long? Revision, AuditRights? Rights);
public sealed record AuditPage(Guid? TenantId, string Source, AuditEntry[] Items, string? Next);

public static class AuditEndpoints
{
    private const int PageSize = 25;
    private sealed record Cursor(DateTime At, string Key);

    public static void MapAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1").WithTags("Identity").WithMetadata(new AccountAccess());
        group.MapGet("/audit/{source}", (string source, string? cursor, IIdentityAudit audit, IUserActor actor,
            IDataProtectionProvider protection, CancellationToken ct) =>
            Read(null, source, cursor, audit, null, actor, protection, ct));
        group.MapGet("/tenants/{tenantId:guid}/audit/{source}", (Guid tenantId, string source, string? cursor,
            IIdentityAudit audit, ITenantAudit tenants, IUserActor actor, IDataProtectionProvider protection,
            CancellationToken ct) => Read(tenantId, source, cursor, audit, tenants, actor, protection, ct));
    }

    private static async Task<AuditPage> Read(Guid? tenantId, string source, string? cursor, IIdentityAudit audit,
        ITenantAudit? tenants, IUserActor actor, IDataProtectionProvider protection, CancellationToken ct)
    {
        if (source.Length > 16) throw new AccountException(AccountError.Invalid);
        var protector = protection.CreateProtector("CraftOS.Audit.Page.v1", actor.UserId.ToString(),
            tenantId?.ToString() ?? "platform", source).ToTimeLimitedDataProtector();
        var before = Decode(protector, cursor);
        string Encode(DateTime at, string key) =>
            protector.Protect(JsonSerializer.Serialize(new Cursor(at, key)), TimeSpan.FromMinutes(15));

        if (source == "changes" && tenantId is Guid id && tenants is not null)
        {
            var revision = before is null ? long.MaxValue : long.Parse(before.Key, CultureInfo.InvariantCulture);
            var events = await tenants.ReadChanges(id, revision, ct);
            var items = events.Take(PageSize).Select(e => new AuditEntry(e.OccurredAt, e.ActorId, e.SubjectId,
                e.CompanyId, e.Action, "succeeded", e.Revision, null)).ToArray();
            var last = items.LastOrDefault();
            return new(tenantId, source, items, events.Length > PageSize && last is not null
                ? Encode(last.OccurredAt, last.Revision!.Value.ToString(CultureInfo.InvariantCulture)) : null);
        }

        var rows = await audit.Read(tenantId, source, before?.At ?? DateTime.MaxValue, before?.Key ?? "", ct);
        return new(tenantId, source, rows.Take(PageSize).Select(e => new AuditEntry(e.OccurredAt, e.ActorId,
            e.TargetId, null, e.Action, e.Outcome, e.Revision, e.Rights)).ToArray(), rows.Length > PageSize
                ? Encode(rows[PageSize - 1].OccurredAt, rows[PageSize - 1].Position) : null);
    }

    private static Cursor? Decode(ITimeLimitedDataProtector protector, string? value)
    {
        if (value is null) return null;
        if (value.Length is 0 or > 2048) throw new AccountException(AccountError.Invalid);
        try
        {
            return JsonSerializer.Deserialize<Cursor>(protector.Unprotect(value))
                ?? throw new AccountException(AccountError.Invalid);
        }
        catch (Exception e) when (e is CryptographicException or JsonException or FormatException)
        {
            throw new AccountException(AccountError.Invalid);
        }
    }
}
