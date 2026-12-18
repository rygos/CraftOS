using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;
using static CraftOS.Inventory.WarehouseRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook : IWarehouses
{
    private static bool Manager(ModuleActor actor) => actor.Can("inventory.warehouses.manage");

    private static StorageRights Rights(ModuleActor actor) => new(Manager(actor), actor.Can("inventory.hazards.edit"),
        actor.Can("inventory.safety.approve"), actor.Can("inventory.places.release"),
        actor.Can("inventory.consignment.post") && actor.Can("inventory.stock.post") &&
        actor.Can("purchasing.suppliers.read"), actor.Can("purchasing.suppliers.read"), actor.Can("inventory.counts.read"));

    private Task Check(Guid tenant, Guid company, bool manage, CancellationToken ct) =>
        gate.WithActor(tenant, actor =>
        {
            if (!Allowed(actor, company, manage ? "manage" : "read")) throw Forbidden();
            return Task.FromResult(true);
        }, ct);

    private IQueryable<WarehouseGrant> ActiveGrants(Guid tenant, Guid company)
    {
        var grants = Rows<WarehouseGrant>(tenant, company);
        return grants.Where(g => !grants.Any(newer => newer.WarehouseId == g.WarehouseId &&
            newer.MembershipId == g.MembershipId && newer.Revision > g.Revision));
    }

    private IQueryable<Warehouse> Visible(Guid tenant, Guid company, ModuleActor actor, bool book = false)
    {
        var warehouses = Rows<Warehouse>(tenant, company);
        if (Manager(actor)) return warehouses;
        var grants = ActiveGrants(tenant, company).Where(g => g.MembershipId == actor.MembershipId &&
            g.UserId == actor.UserId && (g.Access == "book" || !book && g.Access == "read"));
        return warehouses.Where(w => grants.Any(g => g.WarehouseId == w.Id));
    }

    private async Task<Warehouse?> Writable(Guid tenant, Guid company, ModuleActor actor, string code, CancellationToken ct)
    {
        var warehouse = await Visible(tenant, company, actor, true).SingleOrDefaultAsync(w => w.Code == code, ct);
        if (warehouse == null && await Rows<Warehouse>(tenant, company).AnyAsync(ct))
        {
            if (Manager(actor)) throw Conflict();
            throw Forbidden();
        }
        return warehouse;
    }

    private async Task<WarehouseRow[]> Overview(Guid tenant, Guid company, ModuleActor actor, WarehouseBranch[] branches,
        Guid? id, CancellationToken ct)
    {
        var canBook = Visible(tenant, company, actor, true);
        var locations = Rows<StorageLocation>(tenant, company);
        var bins = Rows<StorageBin>(tenant, company);
        var accounts = Rows<StockAccount>(tenant, company);
        var list = await Visible(tenant, company, actor).Where(w => id == null || w.Id == id).OrderBy(w => w.Code)
            .Select(w => new
            {
                Warehouse = w, Write = canBook.Any(other => other.Id == w.Id),
                Locations = locations.Count(l => l.WarehouseId == w.Id), Places = bins.Count(b => b.WarehouseId == w.Id),
                Accounts = accounts.Count(a => a.Warehouse == w.Code)
            }).ToArrayAsync(ct);
        var byId = branches.ToDictionary(b => b.Id);
        return list.Select(row =>
        {
            var w = row.Warehouse;
            return new WarehouseRow(w.Id, w.Code, w.Name, w.Kind, byId.GetValueOrDefault(w.BranchId) ?? throw Unavailable(),
                w.Assignment, row.Write, row.Locations, row.Places, row.Accounts);
        }).ToArray();
    }

    public async Task<WarehouseIndex> Directory(Guid tenant, Guid company, CancellationToken ct)
    {
        await Check(tenant, company, false, ct);
        var branches = await sources.Branches(tenant, company, ct);
        return await Scope(tenant, company, "read", async actor =>
        {
            var visible = await Overview(tenant, company, actor, branches, null, ct);
            var warehouses = Rows<Warehouse>(tenant, company);
            var unassigned = Manager(actor) ? await Rows<StockAccount>(tenant, company)
                .Where(a => !warehouses.Any(w => w.Code == a.Warehouse))
                .Select(a => a.Warehouse).Distinct().OrderBy(w => w).ToArrayAsync(ct) : [];
            return new WarehouseIndex(Rights(actor), Manager(actor) ? branches : [], visible, unassigned,
                visible.Length != 0 || await warehouses.AnyAsync(ct));
        }, ct);
    }

    public async Task<WarehouseRow> Register(Guid tenant, Guid company, RegisterWarehouse input, CancellationToken ct)
    {
        await Check(tenant, company, true, ct);
        var branches = await sources.Branches(tenant, company, ct);
        if (!branches.Any(b => b.Id == input.BranchId) || input.FirstPlace == null) throw Invalid();
        var reference = Assignment(input.Kind, input.Assignment);
        return await Scope(tenant, company, "manage", async actor =>
        {
            var warehouse = new Warehouse(tenant, company, Guid.CreateVersion7(), Number(input.Code),
                Text(input.Name, 120), input.Kind!, input.BranchId, reference, actor.UserId, Now);
            db.Add(warehouse);
            await AddPlace(warehouse, input.FirstPlace, true, actor, ct);
            return (await Overview(tenant, company, actor, branches, warehouse.Id, ct)).Single();
        }, ct);
    }

    public Task<StoragePlace> Add(Guid tenant, Guid company, Guid warehouse, AddPlace input, CancellationToken ct) =>
        Scope(tenant, company, "manage", async actor =>
        {
            var current = await Rows<Warehouse>(tenant, company).SingleOrDefaultAsync(w => w.Id == warehouse, ct)
                ?? throw Missing();
            return await AddPlace(current, input, false, actor, ct);
        }, ct);

    private async Task<StoragePlace> AddPlace(Warehouse warehouse, AddPlace input, bool initial, ModuleActor actor,
        CancellationToken ct)
    {
        var code = Number(input.Location);
        var name = Text(input.LocationName, 120);
        var location = await Rows<StorageLocation>(warehouse.TenantId, warehouse.CompanyId)
            .SingleOrDefaultAsync(l => l.WarehouseId == warehouse.Id && l.Code == code, ct);
        if (location == null)
        {
            location = new StorageLocation(warehouse.TenantId, warehouse.CompanyId, warehouse.Id, Guid.CreateVersion7(),
                code, name, actor.UserId, Now);
            db.Add(location);
        }
        else if (location.Name != name) throw Conflict();
        var bin = new StorageBin(warehouse.TenantId, warehouse.CompanyId, warehouse.Id, location.Id,
            Guid.CreateVersion7(), Number(input.Code), Text(input.Name, 120), initial, actor.UserId, Now);
        db.Add(bin);
        await db.SaveChangesAsync(ct);
        return new StoragePlace(bin.Id, code, name, bin.Code, bin.Name, initial, null);
    }

    private static WarehousePermission Permission(WarehouseMember member, WarehouseGrant? grant) =>
        new(member, grant?.Revision ?? 0, grant?.Access ?? "none", grant?.Reason, grant?.ActorId, grant?.OccurredAt);

    public async Task<WarehousePermission[]> Members(Guid tenant, Guid company, Guid warehouse, CancellationToken ct)
    {
        await Check(tenant, company, true, ct);
        var members = await sources.Members(tenant, company, ct);
        return await Scope(tenant, company, "read", async actor =>
        {
            if (!Manager(actor)) throw Forbidden();
            if (!await Rows<Warehouse>(tenant, company).AnyAsync(w => w.Id == warehouse, ct)) throw Missing();
            var grants = await ActiveGrants(tenant, company).Where(g => g.WarehouseId == warehouse)
                .ToDictionaryAsync(g => g.MembershipId, ct);
            return members.Where(m => m.UserId != actor.UserId)
                .Select(m => Permission(m, grants.GetValueOrDefault(m.MembershipId))).ToArray();
        }, ct);
    }

    public async Task<WarehousePermission> Assign(Guid tenant, Guid company, Guid warehouse, AssignWarehouse input,
        CancellationToken ct)
    {
        await Check(tenant, company, true, ct);
        var member = (await sources.Members(tenant, company, ct))
            .SingleOrDefault(m => m.MembershipId == input.MembershipId) ?? throw Invalid();
        return await Scope(tenant, company, "manage", async actor =>
        {
            if (member.UserId == actor.UserId) throw Invalid();
            if (!await Rows<Warehouse>(tenant, company).AnyAsync(w => w.Id == warehouse, ct)) throw Missing();
            var grant = await ActiveGrants(tenant, company).SingleOrDefaultAsync(g => g.WarehouseId == warehouse &&
                g.MembershipId == member.MembershipId, ct);
            CheckRevision(input.Revision, grant?.Revision ?? 0);
            var access = WarehouseRules.Access(input.Access);
            if ((grant?.Access ?? "none") == access) throw Invalid();
            var next = new WarehouseGrant(tenant, company, warehouse, member.MembershipId, member.UserId,
                input.Revision + 1, access, Text(input.Reason), actor.UserId, Now);
            db.Add(next);
            await db.SaveChangesAsync(ct);
            return Permission(member, next);
        }, ct);
    }
}
