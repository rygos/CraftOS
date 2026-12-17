using System.Text.Json;
using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

public sealed class IdentityAudit(IdentityDbContext db, IUserActor actor, IRoleAdministration administration) : IIdentityAudit
{
    private sealed record Row(string Position, DateTime OccurredAt, Guid ActorId, Guid? TargetId, string Action,
        long? Revision, string? Rights);
    private sealed record Details(Guid? MembershipId, Guid[]? RoleIds, string[]? Allow, string[]? Deny);

    public Task<IdentityEvent[]> Read(Guid? tenantId, string source, DateTime before, string position, CancellationToken ct)
    {
        if (tenantId is Guid id)
        {
            if (source != "permissions") throw new AccountException(AccountError.Invalid);
            return administration.WithDirectory(id, _ => Query(id, source, before, position, ct), ct);
        }
        if (!actor.CanManageUsers) throw new AccountException(AccountError.Forbidden);
        if (source is not ("accounts" or "access" or "network")) throw new AccountException(AccountError.Invalid);
        return Query(null, source, before, position, ct);
    }

    private Task<IdentityEvent[]> Query(Guid? tenantId, string source, DateTime before, string position, CancellationToken ct) =>
        db.Run(actor.UserId, tenantId is null, async () =>
        {
            if (tenantId is Guid id) await PermissionScope.Select(db, id, null, true, ct);
            var scope = tenantId is null ? "platform" : "permissions";
            await db.Database.ExecuteSqlAsync($"SELECT pg_catalog.set_config('craftos.audit_reader', {scope}, true)", ct);
            var rows = await db.Database.SqlQuery<Row>($"""
                SELECT event_key AS "Position", occurred_at AS "OccurredAt", actor_id AS "ActorId",
                    target_id AS "TargetId", action AS "Action", revision AS "Revision", rights AS "Rights"
                FROM identity.audit_timeline
                WHERE source = {source} AND tenant_id IS NOT DISTINCT FROM {tenantId}::uuid
                    AND (occurred_at, event_key) < ({before}, {position})
                ORDER BY occurred_at DESC, event_key DESC LIMIT 26
                """).ToArrayAsync(ct);
            return rows.Select(row => new IdentityEvent(row.Position, row.OccurredAt, row.ActorId, row.TargetId,
                row.Action, row.Action is "access.forbidden" or "network.denied" or "token.denied" ? "denied" : "succeeded",
                row.Revision, Project(row.Rights))).ToArray();
        }, ct);

    private static AuditRights? Project(string? json)
    {
        if (json is null) return null;
        var rights = JsonSerializer.Deserialize<Details>(json) ?? throw new AccountException(AccountError.Conflict);
        return new(rights.MembershipId, rights.RoleIds ?? [],
            (rights.Allow ?? []).Where(PermissionNames.Known).ToArray(),
            (rights.Deny ?? []).Where(PermissionNames.Known).ToArray());
    }

    public Task Refused(Refusal reason, CancellationToken ct) => db.Run(actor.UserId, false, async () =>
    {
        var action = reason switch
        {
            Refusal.Network => "network.denied",
            Refusal.TokenScope => "token.denied",
            _ => "access.forbidden"
        };
        db.Record(actor.UserId, actor.UserId, null, action);
        await db.SaveChangesAsync(ct);
        return true;
    }, ct);
}
