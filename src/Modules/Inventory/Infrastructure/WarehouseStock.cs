using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;
using static CraftOS.Inventory.WarehouseRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook
{
    private sealed record Position(Guid AccountId, Guid PlaceId, Guid? SupplierId, string? Number, string? Name,
        decimal Own, decimal Consigned);

    private async Task<Position[]> Positions(Guid tenant, Guid company, Guid[] ids, Guid initial, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var movements = Rows<StockEntry>(tenant, company).Where(e => ids.Contains(e.AccountId));
        var sums = movements.GroupBy(e => new { e.AccountId, Place = e.PlaceId ?? initial, e.SupplierId })
            .Select(g => new
            {
                g.Key.AccountId, g.Key.Place, g.Key.SupplierId, Last = g.Max(e => e.Sequence),
                Own = g.Sum(e => e.Kind == "consign" || e.Kind == "return" ? 0m : e.Delta),
                Consigned = g.Sum(e => e.Kind == "take" ? -e.Delta : e.Kind == "consign" || e.Kind == "return" ? e.Delta : 0m)
            });
        return await (from sum in sums
                      join e in movements on new { sum.AccountId, Sequence = sum.Last } equals new { e.AccountId, e.Sequence }
                      select new Position(sum.AccountId, sum.Place, sum.SupplierId, e.SupplierNumber, e.SupplierName,
                          sum.Own, sum.Consigned)).ToArrayAsync(ct);
    }

    private static PlaceQuantity[] Quantities(IEnumerable<Position> positions, bool showSuppliers) =>
        positions.GroupBy(p => p.PlaceId).Select(group =>
        {
            var consigned = group.Where(r => r.Consigned > 0);
            VendorQuantity[] suppliers = showSuppliers
                ? consigned.OrderBy(r => r.Number).Select(r =>
                    new VendorQuantity(r.SupplierId, r.Number, r.Name, Format(r.Consigned))).ToArray()
                : consigned.Any() ? [new VendorQuantity(null, null, null, Format(consigned.Sum(r => r.Consigned)))] : [];
            return new PlaceQuantity(group.Key, Format(group.Sum(p => p.Own)), suppliers);
        }).Where(p => p.Own != "0" || p.Consignments.Length != 0).ToArray();

    private async Task<StoragePlace[]> Places(Guid tenant, Guid company, Guid warehouse, CancellationToken ct) =>
        (await SitePlaces(tenant, company, [warehouse], ct)).GetValueOrDefault(warehouse) ?? [];

    private async Task<Dictionary<Guid, StoragePlace[]>> SitePlaces(Guid tenant, Guid company, Guid[] warehouses,
        CancellationToken ct)
    {
        var permits = Rows<BinPermit>(tenant, company);
        var latest = permits.Where(p => !permits.Any(newer => newer.PlaceId == p.PlaceId && newer.Revision > p.Revision));
        var locations = Rows<StorageLocation>(tenant, company).Where(l => warehouses.Contains(l.WarehouseId));
        var bins = Rows<StorageBin>(tenant, company).Where(b => warehouses.Contains(b.WarehouseId));
        var places = await (from bin in bins
                            join location in locations on bin.LocationId equals location.Id
                            join permit in latest on bin.Id equals permit.PlaceId into history
                            from decision in history.DefaultIfEmpty()
                            orderby location.Code, bin.Code
                            select new { Bin = bin, Location = location, Permit = decision }).ToArrayAsync(ct);
        return places.GroupBy(p => p.Bin.WarehouseId).ToDictionary(g => g.Key, g => g.Select(p =>
            new StoragePlace(p.Bin.Id, p.Location.Code, p.Location.Name, p.Bin.Code,
                p.Bin.Name, p.Bin.Initial, p.Permit is null ? null : PermitInfo(p.Permit))).ToArray());
    }

    public async Task<WarehouseView> View(Guid tenant, Guid company, Guid warehouse, Guid? after, CancellationToken ct)
    {
        await Check(tenant, company, false, ct);
        var branches = await sources.Branches(tenant, company, ct);
        return await Scope(tenant, company, "read", async actor =>
        {
            var head = (await Overview(tenant, company, actor, branches, warehouse, ct)).SingleOrDefault() ?? throw Missing();
            var places = await Places(tenant, company, head.Id, ct);
            var first = places.Single(p => p.Initial);
            var rows = await Rows<StockAccount>(tenant, company)
                .Where(a => a.Warehouse == head.Code && (after == null || a.Id.CompareTo(after.Value) < 0))
                .OrderByDescending(a => a.Id).Take(26).ToArrayAsync(ct);
            var page = rows.Take(25).ToArray();
            var stocks = await Balances(tenant, company, page, ct);
            var positions = await Positions(tenant, company, page.Select(a => a.Id).ToArray(), first.Id, ct);
            var materials = page.Select(a => a.VariantId).ToArray();
            var notices = Rows<MaterialSafety>(tenant, company);
            var latest = await notices.Where(h => materials.Contains(h.VariantId) &&
                !notices.Any(newer => newer.VariantId == h.VariantId && newer.Revision > h.Revision))
                .ToDictionaryAsync(h => h.VariantId, ct);
            var display = Rights(actor).Suppliers;
            var items = stocks.Select(stock => new StoredArticle(stock,
                latest.TryGetValue(stock.Article.VariantId, out var h) ? Safety(h) : null,
                Quantities(positions.Where(p => p.AccountId == stock.Id), display))).ToArray();
            items = await WithRefills(company, actor, head, places, items, ct);
            return new WarehouseView(head, places, items, rows.Length > 25 ? rows[24].Id : null);
        }, ct);
    }

    private static Movement DescribeMovement(StockEntry entry, StoragePlace[] places, bool suppliers)
    {
        var place = entry.PlaceId is Guid id ? places.Single(p => p.Id == id) : places.SingleOrDefault(p => p.Initial);
        var address = place == null ? null : new WarehouseAddress(place.Id, place.Location, place.Code,
            suppliers ? entry.SupplierNumber : null, suppliers ? entry.SupplierName : null,
            entry.SafetyRevision, entry.PermitRevision);
        return new Movement(entry.Sequence, entry.Kind ?? (entry.Delta > 0 ? "in" : "out"), Format(Math.Abs(entry.Delta)),
            entry.Reason, entry.ActorId, entry.OccurredAt, address, entry.Action, entry.Serial, entry.Batch);
    }

    private async Task<StockEntry> PlaceEntry(ModuleActor actor, Guid company, StockBalance balance,
        Warehouse warehouse, PostStockEntry input, decimal delta, string reason, CancellationToken ct,
        decimal movedWithin = 0m)
    {
        var tenant = actor.TenantId;
        if (input.PlaceId is not Guid placeId) throw Invalid();
        var places = await Places(tenant, company, warehouse.Id, ct);
        var place = places.SingleOrDefault(p => p.Id == placeId) ?? throw Invalid();
        var initial = places.Single(p => p.Initial);
        var rows = await Positions(tenant, company, [balance.Id], initial.Id, ct);
        var positions = rows.Where(p => p.PlaceId == placeId).ToArray();
        var kind = input.Kind!;
        CheckPosition(kind, delta, positions.Sum(s => s.Own),
            positions.Where(s => s.SupplierId == input.SupplierId).Sum(s => s.Consigned),
            Read(balance.Available), Read(balance.OnHand) - movedWithin);
        if (input.Serial != null || input.Batch != null || kind == "out")
            await CheckTagBalance(balance, place, input, delta, tenant, company, ct);
        var hazard = await LatestSafety(tenant, company, balance.Article.VariantId, ct);
        if (hazard != null && delta > 0 && (!hazard.Approved || place.Permit?.Allowed != true)) throw Conflict();
        Consignor? supplier = null;
        if (input.SupplierId is Guid supplierId)
        {
            await db.LockSupplier(tenant, supplierId, ct);
            supplier = await sources.Supplier(tenant, supplierId, ct);
            if (!supplier.Active && kind != "return") throw Conflict();
            if (kind == "consign") await articles.VerifySupplier(tenant, balance.Article, supplier.Number, ct);
        }
        var released = hazard != null && delta > 0;
        return new StockEntry(tenant, company, balance.Id, balance.Sequence + 1, input.RequestId, delta,
            reason, actor.UserId, Now, place.Id, kind, supplier?.Id, supplier?.Number, supplier?.Name,
            released ? hazard!.Revision : null, released ? place.Permit!.Revision : null);
    }
}
