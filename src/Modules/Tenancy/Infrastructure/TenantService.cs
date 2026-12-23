using System.Text.Json;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CraftOS.Tenancy;

public sealed partial class TenantService(TenancyDbContext db, ITenantActor actor, ICompanyFeatures features,
    INumberRules numbering, CompanyExportQueue exports, ITenantMemberLabels labels) : ITenants, IOrganizations
{
    public Task<AccountTenants> List(CancellationToken ct) => InTransaction(async () =>
    {
        var ids = await db.Set<Membership>().Where(m => m.UserId == actor.UserId)
            .OrderBy(m => m.TenantId).Select(m => m.TenantId).ToArrayAsync(ct);
        return new AccountTenants(actor.UserId, ids);
    }, ct);

    public Task<TenantChoices> Choices(Guid? after, CancellationToken ct) => InTransaction(async () =>
    {
        if (actor.TokenMembershipId is not null) throw new TenantException(Reason.Forbidden);
        const int limit = 12;
        var ids = await db.Set<Membership>().Where(m => m.UserId == actor.UserId)
            .Where(m => after == null || m.TenantId.CompareTo(after.Value) < 0)
            .OrderByDescending(m => m.TenantId).Select(m => m.TenantId).Take(limit + 1).ToArrayAsync(ct);
        var choices = new List<TenantChoice>();
        foreach (var id in ids.Take(limit))
        {
            // Keep the normal per-tenant RLS selection. Recheck membership in the same statement as the name.
            await SelectScope(id, ct);
            var choice = await db.Set<Tenant>().Where(t => t.Id == id && db.Set<Membership>()
                    .Any(m => m.TenantId == t.Id && m.UserId == actor.UserId))
                .Select(t => new TenantChoice(t.Id, t.Name)).SingleOrDefaultAsync(ct);
            if (choice is not null) choices.Add(choice);
        }
        return new TenantChoices(choices.ToArray(), ids.Length > limit ? ids[limit - 1] : null);
    }, ct);

    public Task<TenantView> Create(Guid requestId, string? name, CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty || !actor.CanCreate) throw new TenantException(Reason.Forbidden);
        if (requestId == Guid.Empty) throw new TenantException(Reason.Invalid);
        var tenant = new Tenant(Guid.CreateVersion7(), Normalize(name), 1, actor.UserId, requestId);
        return InTransaction(() => Insert(tenant, ct), ct);
    }

    private async Task<TenantView> Insert(Tenant tenant, CancellationToken ct)
    {
        await SelectScope(tenant.Id, ct);
        db.Add(tenant);
        db.Add(new Membership(tenant.Id, actor.UserId));
        Record(tenant, "tenant.created", null);
        var eventId = Guid.CreateVersion7();
        db.Add(new Activation(tenant.Id, eventId, JsonSerializer.Serialize(new
        {
            envelopeVersion = 1, eventId, eventType = "tenancy.tenant-activated.v1",
            occurredAt = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", System.Globalization.CultureInfo.InvariantCulture),
            scope = new { level = "tenant", tenantId = tenant.Id },
            aggregate = new { type = "tenant", id = tenant.Id, version = tenant.Revision },
            correlationId = Guid.CreateVersion7(), payload = new { }
        })));
        await db.SaveChangesAsync(ct);
        return await View(tenant, ct);
    }

    public Task<Guid> MembershipId(Guid id, CancellationToken ct) => InTransaction(async () =>
    {
        await Load(id, false, ct);
        return await db.Set<Membership>().Where(m => m.TenantId == id && m.UserId == actor.UserId)
            .Select(m => m.Id).SingleAsync(ct);
    }, ct);

    public Task<T> WithMemberDirectory<T>(Guid tenantId, Func<IReadOnlyDictionary<Guid, Guid>, Task<T>> action, CancellationToken ct) =>
        InTransaction(async () =>
        {
            // Serialize changes to roles with membership changes and all authorized tenant writes.
            var tenant = await Load(tenantId, true, ct);
            if (actor.TokenMembershipId is not null || tenant.CreatorId != actor.UserId)
                throw new TenantException(Reason.Forbidden);
            var members = await db.Set<Membership>().Where(m => m.TenantId == tenantId && m.UserId != tenant.CreatorId)
                .ToDictionaryAsync(m => m.UserId, m => m.Id, ct);
            return await action(members);
        }, ct);

    public Task<TenantView> Read(Guid id, CancellationToken ct) => InTransaction(async () =>
        await View(await Load(id, false, ct), ct), ct);

    public Task<TenantView> Rename(Guid id, long revision, string? name, CancellationToken ct) =>
        Update(id, revision, Operation.Rename, tenant =>
        {
            db.Entry(tenant).Property(t => t.Name).CurrentValue = Normalize(name);
            Record(tenant, "tenant.renamed", null);
            return Task.CompletedTask;
        }, ct);

    public Task<TenantView> SetMember(Guid id, long revision, Guid userId, bool include, CancellationToken ct) =>
        Update(id, revision, Operation.Manage, async tenant =>
        {
            if (userId == tenant.CreatorId) throw new TenantException(Reason.Conflict);
            var member = await db.Set<Membership>().SingleOrDefaultAsync(m => m.TenantId == id && m.UserId == userId, ct);
            if (include == (member is not null)) throw new TenantException(Reason.Conflict);
            if (include)
            {
                if (userId == Guid.Empty || !await actor.IsKnownAccount(userId, ct)) throw new TenantException(Reason.Invalid);
                db.Add(new Membership(id, userId));
            }
            else
            {
                await db.Set<CompanyAccess>().Where(a => a.TenantId == id && a.UserId == userId).ExecuteDeleteAsync(ct);
                db.Remove(member!);
            }
            Record(tenant, include ? "membership.added" : "membership.removed", userId);
        }, ct);

    private enum Operation { Manage, Rename, EditGroups }

    private Task<TenantView> Update(Guid id, long revision, Operation operation, Func<Tenant, Task> apply, CancellationToken ct) =>
        InTransaction(async () =>
        {
            var tenant = await BeginChange(id, revision, operation, ct);
            await apply(tenant);
            await db.SaveChangesAsync(ct);
            return await View(tenant, ct);
        }, ct);

    private async Task<Tenant> BeginChange(Guid id, long revision, Operation operation, CancellationToken ct)
    {
        var tenant = await Load(id, true, ct);
        if (actor.TokenMembershipId is not null) throw new TenantException(Reason.Forbidden);
        if (tenant.CreatorId != actor.UserId)
        {
            var permissions = await Delegated(id, ct);
            var allowed = operation switch
            {
                Operation.Rename => permissions.Rename,
                Operation.EditGroups => permissions.EditGroups,
                _ => false
            };
            if (!allowed) throw new TenantException(Reason.Forbidden);
        }
        Advance(tenant, revision);
        return tenant;
    }

    private void Advance(Tenant tenant, long revision)
    {
        if (tenant.Revision != revision) throw new TenantException(Reason.Conflict);
        db.Entry(tenant).Property(t => t.Revision).CurrentValue = checked(revision + 1);
    }

    private async Task<Tenant> Load(Guid id, bool write, CancellationToken ct)
    {
        // First resolve the selection with only the account's own memberships visible.
        var current = db.Set<Membership>().Where(m => m.TenantId == id && m.UserId == actor.UserId);
        if (actor.TokenMembershipId is Guid binding) current = current.Where(m => m.Id == binding);
        if (id == Guid.Empty || !await current.AnyAsync(ct)) throw new TenantException(Reason.NotFound);
        await SelectScope(id, ct);
        // Membership changes serialize on this same row. Recheck after any lock wait
        // with a fresh READ COMMITTED statement, not an earlier request snapshot.
        var rows = write
            ? db.Set<Tenant>().FromSql($"SELECT * FROM tenancy.tenant WHERE id = {id} FOR UPDATE")
            : db.Set<Tenant>().FromSql($"SELECT * FROM tenancy.tenant WHERE id = {id} FOR SHARE");
        var tenant = await rows.SingleOrDefaultAsync(ct);
        if (tenant is null || !await current.AnyAsync(ct)) throw new TenantException(Reason.NotFound);
        return tenant;
    }

    private async Task<TenantPermissions> Delegated(Guid tenantId, CancellationToken ct)
    {
        if (actor.TokenMembershipId is not null) return new(false, false);
        var binding = await db.Set<Membership>().Where(m => m.TenantId == tenantId && m.UserId == actor.UserId)
            .Select(m => m.Id).SingleAsync(ct);
        return await actor.Permissions(tenantId, binding, ct);
    }

    private async Task<TenantView> View(Tenant tenant, CancellationToken ct)
    {
        var manages = actor.TokenMembershipId is null && tenant.CreatorId == actor.UserId;
        Guid[] members = manages ? await db.Set<Membership>().Where(m => m.TenantId == tenant.Id)
            .OrderBy(m => m.UserId).Select(m => m.UserId).ToArrayAsync(ct) : [];
        var rights = manages ? new TenantPermissions(true, true) : await Delegated(tenant.Id, ct);
        var currentLabels = manages ? await labels.Read(members, ct) : [];
        return new(tenant.Id, tenant.Name, tenant.Revision, manages, members, rights.Rename, rights.EditGroups)
        {
            MemberIdentities = currentLabels.Where(label => members.Contains(label.Id)).ToArray()
        };
    }

    private void Record(Tenant tenant, string action, Guid? subject, Guid? companyId = null) =>
        db.Add(new Change(tenant.Id, tenant.Revision, actor.UserId, action, subject, DateTime.UtcNow, companyId));

    private static string Normalize(string? name)
    {
        var value = name?.Trim();
        if (name is null || value is not { Length: > 0 and <= 120 } || name.Any(char.IsControl))
            throw new TenantException(Reason.Invalid);
        return value;
    }

    private Task SelectScope(Guid id, CancellationToken ct) => db.Database.ExecuteSqlAsync(
        $"SELECT pg_catalog.set_config('craftos.tenant_id', {id.ToString()}, true)", ct);

    private async Task<T> InTransaction<T>(Func<Task<T>> execute, CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty) throw new TenantException(Reason.Forbidden);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlAsync($"""
                SELECT pg_catalog.set_config('craftos.actor_id', {actor.UserId.ToString()}, true),
                       pg_catalog.set_config('craftos.tenant_id', '', true),
                       pg_catalog.set_config('craftos.company_id', '', true)
                """, ct);
            var result = await execute();
            await tx.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateConcurrencyException) { throw new TenantException(Reason.Conflict); }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
            { ConstraintName: "uq_tenant_request" or "uq_branch_code" })
        {
            throw new TenantException(Reason.Conflict);
        }
        finally { db.ChangeTracker.Clear(); }
    }
}
