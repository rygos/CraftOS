using System.Text.Json;
using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

internal static class PermissionScope
{
    internal static Task Select(IdentityDbContext db, Guid tenantId, Guid? membershipId, bool manage, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""
            SELECT pg_catalog.set_config('craftos.tenant_id', {tenantId.ToString()}, true),
                   pg_catalog.set_config('craftos.membership_id', {membershipId?.ToString() ?? string.Empty}, true),
                   pg_catalog.set_config('craftos.role_admin', {(manage ? "yes" : "no")}, true)
            """, ct);

    internal static string[] Resolve(MemberPolicy policy, IEnumerable<PermissionRole> roles) =>
        roles.Where(r => policy.RoleIds.Contains(r.Id)).SelectMany(r => r.Permissions)
            .Where(p => !PermissionNames.PersonalOnly(p))
            .Union(policy.Allow).Except(policy.Deny).Where(PermissionNames.Known)
            // Publication is recorded in Allow/Deny only, never as an effective capability.
            .Where(p => p != PermissionNames.PublishChecklists).Order(StringComparer.Ordinal).ToArray();

    internal static bool ChangesPersonalRights(MemberPolicy? old, MemberPolicy next) =>
        ChangesTransferVotes(old, next)
        || (old?.Allow.Contains(PermissionNames.PublishChecklists) ?? false) != next.Allow.Contains(PermissionNames.PublishChecklists)
        || (old?.Deny.Contains(PermissionNames.PublishChecklists) ?? false) != next.Deny.Contains(PermissionNames.PublishChecklists);

    internal static bool ChangesTransferVotes(MemberPolicy? old, MemberPolicy next) =>
        !Same(old?.Allow, next.Allow) || !Same(old?.Deny, next.Deny);

    private static bool Same(string[]? previous, string[] next) =>
        (previous ?? []).Where(PermissionNames.DirectTransferVote).ToHashSet(StringComparer.Ordinal)
            .SetEquals(next.Where(PermissionNames.DirectTransferVote));
}

public sealed class PermissionReader(IdentityDbContext db) : IPermissionReader
{
    public Task<string[]> Effective(Guid userId, Guid tenantId, Guid membershipId, CancellationToken ct) =>
        db.Run<string[]>(userId, false, async () =>
        {
            await PermissionScope.Select(db, tenantId, membershipId, false, ct);
            var policy = await db.Set<MemberPolicy>().SingleOrDefaultAsync(m =>
                m.TenantId == tenantId && m.MembershipId == membershipId && m.UserId == userId, ct);
            if (policy is null) return [];
            var roles = await db.Set<PermissionRole>().Where(r =>
                r.TenantId == tenantId && policy.RoleIds.Contains(r.Id)).ToArrayAsync(ct);
            return PermissionScope.Resolve(policy, roles).Where(p => !PermissionNames.PersonalOnly(p)).ToArray();
        }, ct);
}

public sealed class PermissionService(IdentityDbContext db, ILoginActor actor, IRoleAdministration administration) : IPermissions
{
    public Task<PermissionView> Read(Guid tenantId, CancellationToken ct) =>
        InDirectory(tenantId, null, null, ct);

    public Task<PermissionView> SaveRole(Guid tenantId, long revision, Guid? id, string? name,
        string[]? permissions, CancellationToken ct) =>
        InDirectory(tenantId, revision, async (_, next) =>
        {
            if (permissions?.Any(PermissionNames.PersonalOnly) == true)
                throw new AccountException(AccountError.Invalid);
            var label = AccessKeys.Label(name);
            var key = label.Normalize().ToUpperInvariant();
            if (key.Length > 160) throw new AccountException(AccountError.Invalid);
            var roles = db.Set<PermissionRole>().Where(r => r.TenantId == tenantId);
            if (await roles.AnyAsync(r => r.NameKey == key && r.Id != id, ct))
                throw new AccountException(AccountError.Conflict);
            var role = new PermissionRole(tenantId, id ?? Guid.CreateVersion7(), label, key, Validate(permissions));
            if (id is null) db.Add(role);
            else
            {
                var old = await roles.SingleOrDefaultAsync(r => r.Id == id, ct)
                    ?? throw new AccountException(AccountError.NotFound);
                db.Entry(old).CurrentValues.SetValues(role);
            }
            Record(tenantId, next, role.Id, id is null ? "role.created" : "role.updated", new { role.Name, role.Permissions });
        }, ct);

    public Task<PermissionView> Assign(Guid tenantId, long revision, Guid userId, Guid membershipId,
        Guid[]? roleIds, string[]? allow, string[]? deny, CancellationToken ct) =>
        InDirectory(tenantId, revision, async (members, next) =>
        {
            if (!members.TryGetValue(userId, out var binding)) throw new AccountException(AccountError.NotFound);
            if (membershipId != binding) throw new AccountException(AccountError.Conflict);
            if (roleIds is null || roleIds.Length > 64 || roleIds.Distinct().Count() != roleIds.Length
                || await db.Set<PermissionRole>().CountAsync(r => r.TenantId == tenantId && roleIds.Contains(r.Id), ct) != roleIds.Length)
                throw new AccountException(AccountError.Invalid);
            var policy = new MemberPolicy(tenantId, binding, userId, roleIds.Order().ToArray(), Validate(allow), Validate(deny));
            if (policy.Allow.Intersect(policy.Deny).Any()) throw new AccountException(AccountError.Invalid);
            var old = await db.Set<MemberPolicy>().SingleOrDefaultAsync(m =>
                m.TenantId == tenantId && m.MembershipId == binding && m.UserId == userId, ct);
            // WithMemberDirectory already holds the tenant FOR UPDATE and verifies
            // its administrator. A full replacement can also revoke by omission.
            if (PermissionScope.ChangesPersonalRights(old, policy))
            {
                if (actor.UserId == userId) throw new AccountException(AccountError.Forbidden);
                await db.LockSession(actor, ct);
            }
            if (old is null) db.Add(policy);
            else db.Entry(old).CurrentValues.SetValues(policy);
            Record(tenantId, next, userId, "permissions.assigned",
                new { policy.MembershipId, policy.RoleIds, policy.Allow, policy.Deny });
        }, ct);

    private Task<PermissionView> InDirectory(Guid tenantId, long? expected,
        Func<IReadOnlyDictionary<Guid, Guid>, long, Task>? change, CancellationToken ct) =>
        administration.WithDirectory(tenantId, members => db.Run(actor.UserId, false, async () =>
        {
            await PermissionScope.Select(db, tenantId, null, true, ct);
            var state = await db.Set<PermissionVersion>().SingleOrDefaultAsync(p => p.TenantId == tenantId, ct);
            var current = state?.Revision ?? 0;
            if (change is not null)
            {
                if (expected != current) throw new AccountException(AccountError.Conflict);
                var next = checked(current + 1);
                await change(members, next);
                if (state is null) db.Add(new PermissionVersion(tenantId, next));
                else db.Entry(state).Property(p => p.Revision).CurrentValue = next;
                await db.SaveChangesAsync(ct);
                current = next;
            }
            return await View(tenantId, current, members, ct);
        }, ct), ct);

    private async Task<PermissionView> View(Guid tenantId, long revision, IReadOnlyDictionary<Guid, Guid> members, CancellationToken ct)
    {
        var roles = await db.Set<PermissionRole>().Where(r => r.TenantId == tenantId)
            .OrderBy(r => r.Name).ThenBy(r => r.Id).ToArrayAsync(ct);
        var bindings = members.Values.ToArray();
        var policies = await db.Set<MemberPolicy>().Where(m => m.TenantId == tenantId && bindings.Contains(m.MembershipId))
            .ToDictionaryAsync(m => m.MembershipId, ct);
        var rows = members.OrderBy(m => m.Key).Select(m =>
        {
            if (!policies.TryGetValue(m.Value, out var policy) || policy.UserId != m.Key)
                return new MemberRights(m.Key, m.Value, [], [], [], []);
            return new MemberRights(m.Key, m.Value, policy.RoleIds, policy.Allow, policy.Deny, PermissionScope.Resolve(policy, roles));
        }).ToArray();
        return new(revision, roles.Select(r => new RoleView(r.Id, r.Name, r.Permissions.Where(p => !PermissionNames.PersonalOnly(p)).ToArray())).ToArray(), rows);
    }

    private static string[] Validate(string[]? permissions)
    {
        if (permissions is null || permissions.Any(p => !PermissionNames.Known(p))
            || permissions.Distinct().Count() != permissions.Length) throw new AccountException(AccountError.Invalid);
        return permissions.Order(StringComparer.Ordinal).ToArray();
    }

    private void Record(Guid tenantId, long revision, Guid target, string action, object changes) =>
        db.Add(new PermissionAudit(tenantId, revision, actor.UserId, target, action,
            JsonSerializer.Serialize(changes), DateTime.UtcNow));
}
