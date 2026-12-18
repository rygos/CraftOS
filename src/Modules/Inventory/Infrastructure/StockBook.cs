using System.Data;
using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook(InventoryDbContext db, ITenantGate gate, StockArticles articles,
    IWarehouseSources sources, TimeProvider clock) : IStockBook
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private static bool Allowed(ModuleActor actor, Guid? company, string operation) =>
        actor.Can("inventory.stock.read") && actor.Can("catalog.products.read") &&
        (company is null || actor.Companies.Any(c => c.Id == company)) && operation switch
        {
            "access" or "read" => true,
            "open" or "change" or "prepare" => actor.Can("inventory.levels.edit"),
            "post" => actor.Can("inventory.stock.post"),
            "manage" => Manager(actor),
            "price" => Permissions(actor).EditPrice,
            "reserve" => Permissions(actor).Reserve,
            "counts" => actor.Can("inventory.counts.read"),
            "count" => CanCount(actor),
            "count-review" => CanDecide(actor),
            "permit" => actor.Can("inventory.places.release"),
            "mark" => actor.Can("inventory.hazards.edit"),
            "approve" => actor.Can("inventory.safety.approve"),
            _ => false
        };

    private Task<T> Scope<T>(Guid tenant, Guid? company, string operation, Func<ModuleActor, Task<T>> action,
        CancellationToken ct)
    {
        var write = operation is "open" or "change" or "post" or "manage" or "permit" or "mark" or "approve" or "price" or "reserve"
            or "count" or "count-review";
        var scope = operation switch
        {
            "price" or "reserve" or "count" => "manage",
            "counts" => "read",
            "count-review" => "post",
            _ => operation
        };
        return db.RunScoped(gate, tenant, "inventory." + scope, actor => Allowed(actor, company, operation),
            async actor =>
            {
                if (company is Guid selected)
                {
                    var rights = Permissions(actor);
                    await db.Database.ExecuteSqlAsync($"""
                        SELECT set_config('craftos.company_id', {selected.ToString()}, true),
                               set_config('craftos.inventory_manager', {(Manager(actor) ? "yes" : "no")}, true),
                               set_config('craftos.inventory_orders', {(rights.Orders ? "yes" : "no")}, true),
                               set_config('craftos.inventory_reserve', {(rights.Reserve ? "yes" : "no")}, true),
                               set_config('craftos.inventory_value', {(rights.Value ? "yes" : "no")}, true),
                               set_config('craftos.inventory_mode', {operation}, true)
                        """, ct);
                    if (write) await db.LockSupply(tenant, selected, ct);
                }
                return await action(actor);
            }, ct, write ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead);
    }

    private IQueryable<T> Rows<T>(Guid tenant, Guid company) where T : class =>
        db.Set<T>().AsNoTracking().Where(r => EF.Property<Guid>(r, "TenantId") == tenant &&
            EF.Property<Guid>(r, "CompanyId") == company);

    public Task<StockAccess> Access(Guid tenant, CancellationToken ct) =>
        Scope(tenant, null, "access", actor => Task.FromResult(new StockAccess(
            actor.Companies.Select(c => new StockCompany(c.Id, c.Name)).ToArray(),
            actor.Can("inventory.levels.edit"), actor.Can("inventory.stock.post"),
            actor.Can("purchasing.orders.edit") && actor.Can("purchasing.orders.read") &&
            actor.Can("purchasing.suppliers.read") && actor.Can("purchasing.agreements.read"))), ct);

    private static StockLimits Limits(StockPolicy p) =>
        new(p.Revision, Format(p.Minimum), Format(p.Reorder), Format(p.Target), p.Enabled, p.Reason, p.ActorId, p.OccurredAt);

    private async Task<StockBalance[]> Balances(Guid tenant, Guid company, StockAccount[] accounts, CancellationToken ct)
    {
        if (accounts.Length == 0) return [];
        var ids = accounts.Select(a => a.Id).ToArray();
        var policies = Rows<StockPolicy>(tenant, company);
        var latest = await policies.Where(p => ids.Contains(p.AccountId) &&
            !policies.Any(other => other.AccountId == p.AccountId && other.Revision > p.Revision))
            .ToDictionaryAsync(p => p.AccountId, ct);
        var booked = await Rows<StockEntry>(tenant, company).Where(m => ids.Contains(m.AccountId))
            .GroupBy(m => m.AccountId)
            .Select(g => new { Id = g.Key, Sequence = g.Max(m => m.Sequence), Total = g.Sum(m => m.Kind == "consign" || m.Kind == "return" ? 0m : m.Delta) })
            .ToDictionaryAsync(g => g.Id, ct);
        var holds = await Rows<MaterialHold>(tenant, company).Where(m => ids.Contains(m.AccountId))
            .GroupBy(m => m.AccountId).Select(g => new { Id = g.Key, Quantity = g.Sum(m => m.Delta) })
            .ToDictionaryAsync(g => g.Id, g => g.Quantity, ct);
        return accounts.Select(a =>
        {
            if (!latest.TryGetValue(a.Id, out var policy)) throw Unavailable();
            var journal = booked.GetValueOrDefault(a.Id);
            var total = journal?.Total ?? 0m;
            var reserved = holds.GetValueOrDefault(a.Id);
            var item = new StockArticle(a.ProductId, a.VariantId, a.Number, a.Name, a.Variant);
            return new StockBalance(a.Id, a.Warehouse, item, a.Unit, Limits(policy), journal?.Sequence ?? 0,
                Format(total), Format(reserved), Format(total - reserved));
        }).ToArray();
    }

    private async Task<StockBalance> Current(Guid tenant, Guid company, Guid id, CancellationToken ct)
    {
        var account = await Rows<StockAccount>(tenant, company).SingleOrDefaultAsync(a => a.Id == id, ct) ?? throw Missing();
        return (await Balances(tenant, company, [account], ct)).Single();
    }

    public Task<StockBalance> Balance(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scope(tenant, company, "read", _ => Current(tenant, company, id, ct), ct);

    public Task<StockPage> List(Guid tenant, Guid company, string? warehouse, Guid? after, CancellationToken ct) =>
        Scope(tenant, company, "read", async _ =>
        {
            var code = warehouse is null ? null : Number(warehouse);
            var rows = await Rows<StockAccount>(tenant, company)
                .Where(a => (code == null || a.Warehouse == code) && (after == null || a.Id.CompareTo(after.Value) < 0))
                .OrderByDescending(a => a.Id).Take(26).ToArrayAsync(ct);
            return new StockPage(await Balances(tenant, company, rows.Take(25).ToArray(), ct),
                rows.Length > 25 ? rows[24].Id : null);
        }, ct);

    public Task<StockHistory> History(Guid tenant, Guid company, Guid id, long? before, CancellationToken ct) =>
        Scope(tenant, company, "read", async actor =>
        {
            if (before is <= 0) throw Invalid();
            var balance = await Current(tenant, company, id, ct);
            var rows = await Rows<StockEntry>(tenant, company).Where(m => m.AccountId == id &&
                (before == null || m.Sequence < before)).OrderByDescending(m => m.Sequence).Take(26).ToArrayAsync(ct);
            var policies = await Rows<StockPolicy>(tenant, company).Where(p => p.AccountId == id)
                .OrderByDescending(p => p.Revision).Take(25).ToArrayAsync(ct);
            var warehouse = await Visible(tenant, company, actor)
                .SingleOrDefaultAsync(w => w.Code == balance.Warehouse, ct);
            var places = warehouse == null ? [] : await Places(tenant, company, warehouse.Id, ct);
            var writable = warehouse == null ? !await Rows<Warehouse>(tenant, company).AnyAsync(ct)
                : await Visible(tenant, company, actor, true).AnyAsync(w => w.Id == warehouse.Id, ct);
            return new StockHistory(balance, rows.Take(25).Select(m =>
                DescribeMovement(m, places, Rights(actor).Suppliers)).ToArray(), rows.Length > 25 ? rows[24].Sequence : null,
                policies.Select(Limits).ToArray(), warehouse?.Id, writable);
        }, ct);

    public StockAdvice Advise(StockThresholds balance, decimal incoming, decimal pending, bool otherUnits) =>
        Suggest(balance, incoming, pending, otherUnits);
}
