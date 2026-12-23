using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

public sealed partial class CustomerService : IProperties, IPropertyReferenceReader
{
    public Task<PropertyPage> Properties(Guid tenantId, Guid customerId, bool archived, Guid? after, CancellationToken ct) =>
        PropertyScope<PropertyPage>(tenantId, null, false, false, async scope =>
        {
            await Get(tenantId, customerId, ct);
            var query = Estates(tenantId).AsNoTracking().Where(p => p.CustomerId == customerId && p.Archived == archived);
            if (after is Guid cursor) query = query.Where(p => p.Id.CompareTo(cursor) > 0);
            var list = await query.OrderBy(p => p.Id).Take(PageSize + 1).ToArrayAsync(ct);
            return new(list.Take(PageSize).Select(Summary).ToArray(), list.Length > PageSize ? list[PageSize - 1].Id : null,
                scope.Rights.Properties);
        }, ct);

    public Task<PropertyView> Property(Guid tenantId, Guid propertyId, CancellationToken ct) =>
        PropertyScope(tenantId, propertyId, false, true, async scope =>
            await ViewProperty(scope, await GetEstate(tenantId, propertyId, ct), ct), ct);

    public Task<PropertyReference> Resolve(Guid tenantId, Guid customerId, Guid propertyId, CancellationToken ct) =>
        PropertyScope<PropertyReference>(tenantId, propertyId, false, false, async _ =>
        {
            var estate = await GetEstate(tenantId, propertyId, ct);
            if (estate.CustomerId != customerId) throw Missing();
            var customer = await Get(tenantId, customerId, ct);
            if (customer.Archived) customer = await Successor(tenantId, customerId, ct) ?? throw Conflict();
            if (estate.Archived || customer.Archived) throw Conflict();
            return new(tenantId, customerId, propertyId, customer.Number, customer.Name, estate.Number, estate.Name,
                customer.Revision, estate.Revision);
        }, ct);

    // The consumer supplies only sites already visible in its project. Keep customer and site
    // availability stable until its action (including the time entry commit) finishes.
    public Task<T> WithActiveSites<T>(Guid tenantId, Guid customerId, Func<CustomerScope,
        Func<Guid[], Task<Guid[]>>, Task<T>> action, CancellationToken ct) =>
        InScope(tenantId, async scope =>
        {
            if (!scope.Rights.Properties.Read) throw Forbidden();
            var key = $"{tenantId:N}/{customerId:N}";
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.crm_link', {customerId.ToString()}, true),
                       set_config('craftos.crm_properties', 'read', true)
                """, ct);
            await ActiveParty(tenantId, customerId, ct);
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.active_sites'), hashtext({key}))", ct);
            return await action(scope, ids => Estates(tenantId).AsNoTracking()
                .Where(p => p.CustomerId == customerId && !p.Archived && ids.Contains(p.Id))
                .Select(p => p.Id).ToArrayAsync(ct));
        }, ct, System.Data.IsolationLevel.ReadCommitted);

    public Task<PropertyView> AddProperty(Guid tenantId, Guid customerId, string? number, string? name, CancellationToken ct) =>
        AddProperty(tenantId, customerId, number, name, null, ct);

    public Task<PropertyView> AddProperty(Guid tenantId, Guid customerId, string? number, string? name, Guid? requestId, CancellationToken ct)
    {
        var id = Guid.CreateVersion7();
        return PropertyScope(tenantId, id, true, false, async scope =>
        {
            if (requestId == Guid.Empty) throw Invalid();
            await NumberLock(tenantId, PropertySeries, ct);
            await ActiveParty(tenantId, customerId, ct);
            var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { customerId, number, name })));
            if (requestId is Guid request)
            {
                var prior = await db.Set<PropertyCreateReceipt>().SingleOrDefaultAsync(x => x.TenantId == tenantId &&
                    x.ActorId == scope.ActorId && x.RequestId == request, ct);
                if (prior is not null)
                {
                    if (prior.MembershipId != scope.MembershipId || prior.CustomerId != customerId || prior.Digest != digest) throw Conflict();
                    await db.Database.ExecuteSqlAsync($"SELECT pg_catalog.set_config('craftos.crm_property_id', {prior.PropertyId.ToString()}, true)", ct);
                    return await ViewProperty(scope, await GetEstate(tenantId, prior.PropertyId, ct), ct);
                }
            }
            var state = await CurrentNumberSeries(tenantId, PropertySeries, ct);
            if (state?.Edition.Mode == Automatic && requestId is null) throw Invalid();
            var choice = await ChooseNumber(scope, PropertySeries, number, state, ct);
            var row = new Estate(tenantId, id, customerId, choice.Number, Name(name), 1, false);
            db.Add(row);
            if (requestId is Guid newRequest) db.Add(new PropertyCreateReceipt(tenantId, scope.ActorId, newRequest, scope.MembershipId, customerId, id, digest));
            ClaimProperty(scope, id, choice);
            Audit(scope, id, 1, "property.created");
            await db.SaveChangesAsync(ct);
            return await ViewProperty(scope, row, ct);
        }, ct, IsolationLevel.ReadCommitted);
    }

    public Task<PropertyView> RenameProperty(Guid tenantId, Guid propertyId, long revision, string? name, CancellationToken ct) =>
        EditProperty(tenantId, propertyId, revision, "property.renamed", row =>
        {
            db.Entry(row).Property(p => p.Name).CurrentValue = Name(name);
            return Task.CompletedTask;
        }, ct);

    public Task<PropertyView> ArchiveProperty(Guid tenantId, Guid propertyId, long revision, bool archived, CancellationToken ct) =>
        EditProperty(tenantId, propertyId, revision, archived ? "property.archived" : "property.restored", row =>
        {
            if (row.Archived == archived) throw Conflict();
            db.Entry(row).Property(p => p.Archived).CurrentValue = archived;
            return Task.CompletedTask;
        }, ct, restore: !archived);

    public Task<PropertyView> AddNode(Guid tenantId, Guid propertyId, long revision, Guid? parentId, string? kind,
        string? name, CancellationToken ct) =>
        EditProperty(tenantId, propertyId, revision, "property.node_added", async _ =>
        {
            var parent = parentId is Guid id ? await GetNode(tenantId, propertyId, id, ct) : null;
            var clean = Name(name);
            db.Add(new StructureNode(tenantId, Guid.CreateVersion7(), propertyId, parentId, PropertyRules.NodeKind(kind, parent?.Kind),
                clean, clean.Normalize().ToUpperInvariant()));
        }, ct);

    public Task<PropertyView> RenameNode(Guid tenantId, Guid propertyId, long revision, Guid nodeId, string? name, CancellationToken ct) =>
        EditProperty(tenantId, propertyId, revision, "property.node_renamed", async _ =>
        {
            var node = await GetNode(tenantId, propertyId, nodeId, ct);
            var clean = Name(name);
            db.Entry(node).CurrentValues.SetValues(node with { Name = clean, NameKey = clean.Normalize().ToUpperInvariant() });
        }, ct);

    public Task<PropertyView> RemoveNode(Guid tenantId, Guid propertyId, long revision, Guid nodeId, CancellationToken ct) =>
        EditProperty(tenantId, propertyId, revision, "property.node_removed", async _ =>
        {
            var node = await GetNode(tenantId, propertyId, nodeId, ct);
            if (await Nodes(tenantId, propertyId).AnyAsync(n => n.ParentId == nodeId, ct)) throw Conflict();
            db.Remove(node);
        }, ct);

    public Task<PropertyView> ChangeRelation(Guid tenantId, Guid propertyId, long revision, string? role, Guid? customerId,
        DateOnly since, CancellationToken ct) =>
        EditProperty(tenantId, propertyId, revision, "property.relation_changed", async _ =>
        {
            var key = PropertyRules.Role(role);
            var last = await Assignments(tenantId, propertyId).Where(a => a.Role == key)
                .OrderByDescending(a => a.Since).FirstOrDefaultAsync(ct);
            PropertyRules.CheckChange(last, customerId, since);
            if (customerId is Guid next) await ActiveParty(tenantId, next, ct);
            if (last is { Until: null })
            {
                db.Entry(last).Property(a => a.Until).CurrentValue = since;
                // Close the previous period before inserting the successor under the unique open-term index.
                await db.SaveChangesAsync(ct);
            }
            if (customerId is Guid target)
                db.Add(new PropertyAssignment(tenantId, Guid.CreateVersion7(), propertyId, key, target, since, null));
        }, ct, relation: true);

    private IQueryable<Estate> Estates(Guid tenantId) => db.Set<Estate>().Where(p => p.TenantId == tenantId);
    private IQueryable<StructureNode> Nodes(Guid tenantId, Guid propertyId) =>
        db.Set<StructureNode>().Where(n => n.TenantId == tenantId && n.PropertyId == propertyId);
    private IQueryable<PropertyAssignment> Assignments(Guid tenantId, Guid propertyId) =>
        db.Set<PropertyAssignment>().Where(a => a.TenantId == tenantId && a.PropertyId == propertyId);
    private async Task<Estate> GetEstate(Guid tenantId, Guid id, CancellationToken ct) =>
        await Estates(tenantId).SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw Missing();
    private async Task<StructureNode> GetNode(Guid tenantId, Guid propertyId, Guid id, CancellationToken ct) =>
        await Nodes(tenantId, propertyId).SingleOrDefaultAsync(n => n.Id == id, ct) ?? throw Missing();

    private async Task ActiveParty(Guid tenantId, Guid customerId, CancellationToken ct)
    {
        var active = await db.Set<Customer>().FromSql($"""
            SELECT * FROM crm.customer WHERE tenant_id = {tenantId} AND id = {customerId} AND NOT archived FOR SHARE
            """).AsNoTracking().ToArrayAsync(ct);
        if (active.Length != 1) throw Missing();
    }

    private static PropertyRow Summary(Estate row) =>
        new(row.Id, row.CustomerId, row.Number, row.Name, row.Revision, row.Archived);

    private async Task<PropertyView> ViewProperty(CustomerScope scope, Estate row, CancellationToken ct)
    {
        var customer = await Get(scope.TenantId, row.CustomerId, ct);
        var nodes = await Nodes(scope.TenantId, row.Id).OrderBy(n => n.NameKey).ThenBy(n => n.Id)
            .Select(n => new PropertyNode(n.Id, n.ParentId, n.Kind, n.Name)).ToArrayAsync(ct);
        PropertyRelation[]? relations = null;
        if (scope.Rights.Properties.ReadRelations)
            relations = await (from a in Assignments(scope.TenantId, row.Id)
                               join target in Customers(scope.TenantId) on a.CustomerId equals target.Id
                               orderby a.Role, a.Since descending
                               select new PropertyRelation(a.Id, a.Role, a.CustomerId, target.Number, target.Name, a.Since, a.Until))
                .ToArrayAsync(ct);
        return new(Summary(row), customer.Name, nodes, scope.Rights.Properties, relations);
    }

    private Task<PropertyView> EditProperty(Guid tenantId, Guid id, long revision, string action, Func<Estate, Task> edit,
        CancellationToken ct, bool restore = false, bool relation = false) =>
        PropertyScope(tenantId, id, true, true, async scope =>
        {
            if (relation && !scope.Rights.Properties.EditRelations) throw Forbidden();
            var row = await GetEstate(tenantId, id, ct);
            if (row.Revision != revision || (row.Archived && !restore)) throw Conflict();
            await ActiveParty(tenantId, row.CustomerId, ct);
            if (action is "property.archived" or "property.restored")
            {
                var key = $"{tenantId:N}/{row.CustomerId:N}";
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock(hashtext('craftos.active_sites'), hashtext({key}))", ct);
            }
            await edit(row);
            db.Entry(row).Property(p => p.Revision).CurrentValue = revision + 1;
            Audit(scope, id, revision + 1, action);
            await db.SaveChangesAsync(ct);
            return await ViewProperty(scope, row, ct);
        }, ct);

    private Task<T> PropertyScope<T>(Guid tenantId, Guid? propertyId, bool edit, bool relations,
        Func<CustomerScope, Task<T>> action, CancellationToken ct, IsolationLevel isolation = IsolationLevel.RepeatableRead) =>
        InScope(tenantId, async scope =>
        {
            var rights = scope.Rights.Properties;
            if (!rights.Read || (edit && !rights.Edit)) throw Forbidden();
            var relationAccess = !relations || !rights.ReadRelations ? "none" : edit && rights.EditRelations ? "edit" : "read";
            await db.Database.ExecuteSqlAsync($"""
                SELECT pg_catalog.set_config('craftos.crm_properties', {(edit ? "edit" : "read")}, true),
                       pg_catalog.set_config('craftos.crm_property_id', {propertyId?.ToString() ?? string.Empty}, true),
                       pg_catalog.set_config('craftos.crm_relations', {relationAccess}, true)
                """, ct);
            return await action(scope);
        }, ct, isolation);
}
