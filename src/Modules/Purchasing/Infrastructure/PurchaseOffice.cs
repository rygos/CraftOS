using System.Data;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.Postgres;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.PurchaseRules;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice(PurchasingDbContext db, ITenantGate gate, SupplierArticles articles,
    PurchaseSources sources, SupplyPlanner planner, Receiving receiving, TestSupplierMailbox mailbox,
    TimeProvider clock) : IPurchaseOrders
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private PurchaseRights Rights(ModuleActor actor)
    {
        var projects = actor.Can("projects.directory.read") && actor.Can("crm.customers.read");
        var edit = actor.Can("purchasing.orders.edit");
        var approve = actor.Can("purchasing.orders.approve");
        var receipts = actor.Can("purchasing.receipts.read") && actor.Can("inventory.stock.read");
        return new(edit, edit && projects && actor.Can("purchasing.plans.release"), edit && projects,
            actor.Can("purchasing.limits.edit"), approve, approve && actor.Can("purchasing.orders.unlimited"),
            actor.Can("purchasing.orders.send"), actor.Can("purchasing.orders.test"), mailbox.Enabled, receipts, receipts && projects,
            edit && actor.Can("catalog.purchase.read"));
    }

    private bool Allowed(ModuleActor actor, Guid? company, string operation)
    {
        if (operation == "replenish")
            return actor.Can("inventory.stock.read") && actor.Can("catalog.products.read") &&
                actor.Companies.Any(c => c.Id == company);
        if (!actor.Can("purchasing.orders.read") || !actor.Can("purchasing.suppliers.read") ||
            !actor.Can("purchasing.agreements.read") || !actor.Can("catalog.products.read") ||
            company.HasValue && !actor.Companies.Any(c => c.Id == company)) return false;
        var rights = Rights(actor);
        bool CanClaim(string right) => rights.Receipts && actor.Can("purchasing.claims.read") &&
            actor.Can("purchasing.claims." + right);
        return operation switch
        {
            "access" or "orders" => true,
            "deliveries" => rights.Receipts,
            "claims" => rights.Receipts && actor.Can("purchasing.claims.read"),
            "compare" or "match" => rights.Receipts && actor.Can("purchasing.claims.read") &&
                actor.Can("billing.purchases.read") && actor.Can("billing.incoming.read") &&
                actor.Can("projects.costs.read") && actor.Can("projects.directory.read") &&
                actor.Can("projects.orders.read") && actor.Can("crm.properties.read") &&
                (operation == "compare" || rights.Edit && actor.Can("billing.incoming.transfer")),
            "claim-open" or "claim-cancel" => CanClaim("edit"),
            "claim-return" or "claim-guard" => CanClaim("return"),
            "claim-credit" => CanClaim("credit"),
            "claim-review" => CanClaim("approve"),
            "promise" or "receive" => rights.Receipts && actor.Can("purchasing.receipts.receive"),
            "inspect" => rights.Receipts && actor.Can("purchasing.receipts.inspect"),
            "book" => rights.Receipts && actor.Can("purchasing.receipts.receive") && actor.Can("inventory.stock.post"),
            "project" => rights.Projects,
            "plan" => rights.Plans,
            "limit" => rights.ManageLimit,
            "prepare" or "demand" or "start" or "revise" => rights.Edit,
            "approve" => rights.Approve,
            "send" or "verify" => rights.TestEnabled && rights.Send,
            "reply" => rights.TestEnabled && rights.TestSupplier,
            _ => false
        };
    }

    private Task<T> Scope<T>(Guid tenant, Guid? company, string operation, Func<ModuleActor, Task<T>> action,
        CancellationToken ct)
    {
        var matching = operation is "compare" or "match";
        var claims = matching || operation is "claims" or "claim-open" or "claim-cancel" or "claim-return" or "claim-guard"
            or "claim-credit" or "claim-review";
        var goods = claims || operation is "deliveries" or "promise" or "receive" or "inspect" or "book";
        var serialized = goods && operation != "claim-guard" || operation is "replenish" or "limit" or "demand" or "start" or "revise" or "approve" or "send" or "verify" or "reply";
        return db.RunScoped(gate, tenant, "purchasing." + (goods ? "orders" : operation), actor => Allowed(actor, company, operation),
            async actor =>
            {
                if (company.HasValue)
                    await db.Database.ExecuteSqlAsync($"""
                        SELECT set_config('craftos.company_id', {company.Value.ToString()}, true),
                               set_config('craftos.goods_mode', {(claims ? "deliveries" : goods ? operation : "none")}, true),
                               set_config('craftos.claim_mode', {(matching ? "claims" : claims ? operation : "none")}, true),
                               set_config('craftos.match_mode', {(matching ? operation : "none")}, true),
                               set_config('craftos.read_supplier_terms', {(operation == "replenish" ? "no" : "yes")}, true)
                        """, ct);
                if (serialized && company is Guid selected) await db.LockSupply(tenant, selected, ct);
                return await action(actor);
            }, ct, serialized ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead);
    }

    private async Task<PurchaseParty> SupplierAt(Guid tenant, Guid id, bool lockSupplier, CancellationToken ct)
    {
        if (lockSupplier) await db.LockSupplier(tenant, id, ct);
        var supplier = await db.Set<Supplier>().AsNoTracking()
            .SingleOrDefaultAsync(s => s.TenantId == tenant && s.Id == id, ct) ?? throw Missing();
        var last = await db.Set<SupplierRevision>().AsNoTracking().Where(s => s.TenantId == tenant && s.SupplierId == id)
            .OrderByDescending(s => s.Revision).FirstAsync(ct);
        if (!last.Active) throw Conflict();
        return new(id, supplier.Number, last.Name, last.Revision);
    }

    private async Task<PurchaseDiscount?> Terms(Guid tenant, Guid company, Guid supplier, DateOnly on, CancellationToken ct)
    {
        var content = await db.Set<SupplierContract>().AsNoTracking()
            .Where(s => s.TenantId == tenant && s.CompanyId == company && s.SupplierId == supplier)
            .Select(s => s.Content).ToArrayAsync(ct);
        var contract = Effective(content.Select(Decode<AgreementVersion>), on);
        return contract is null ? null : new(contract.Reference, contract.Revision, contract.Discount, contract.Terms);
    }

    private static T Decode<T>(string text) where T : class => JsonSerializer.Deserialize<T>(text) ?? throw Unavailable();

    private IQueryable<T> Rows<T>(Guid tenant, Guid company) where T : class =>
        db.Set<T>().AsNoTracking().Where(row => EF.Property<Guid>(row, "TenantId") == tenant &&
            EF.Property<Guid>(row, "CompanyId") == company);

    private PurchaseAccess AccessFor(ModuleActor actor) => new(BusinessDay(Now),
        actor.Companies.Select(c => new BuyerCompany(c.Id, c.Name)).ToArray(), Rights(actor));

    public Task<PurchaseAccess> Access(Guid tenant, CancellationToken ct) =>
        Scope(tenant, null, "access", actor => Task.FromResult(AccessFor(actor)), ct);

    private async Task<PurchaseLimit?> Limit(Guid tenant, Guid company, CancellationToken ct)
    {
        var row = await Rows<AuthorityLevel>(tenant, company).OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
        return row is null ? null : Decode<PurchaseLimit>(row.Content);
    }

    public Task<PurchaseLimit> SetLimit(Guid tenant, Guid company, SetPurchaseLimit input, CancellationToken ct) =>
        Scope(tenant, company, "limit", async actor =>
        {
            var before = await Limit(tenant, company, ct);
            if ((before?.Revision ?? 0) != input.Revision) throw Conflict();
            var value = new PurchaseLimit(input.Revision + 1, Money(input.Amount), Text(input.Reason, 300), actor.UserId, Now);
            if (value.Amount == before?.Amount) throw Invalid();
            db.Add(new AuthorityLevel(tenant, company, value.Revision, JsonSerializer.Serialize(value),
                value.Actor, value.RecordedAt));
            await db.SaveChangesAsync(ct);
            return value;
        }, ct);

    public Task<PurchaseBoard> Board(Guid tenant, Guid company, CancellationToken ct) =>
        Scope(tenant, company, "orders", async actor => new PurchaseBoard(AccessFor(actor),
            await Limit(tenant, company, ct), await Available(tenant, company, null, ct),
            await Purchases(tenant, company, null, ct)), ct);

    public Task<PurchasePage<DemandLine>> Open(Guid tenant, Guid company, Guid? after, CancellationToken ct) =>
        Scope(tenant, company, "orders", _ => Available(tenant, company, after, ct), ct);

    private async Task<PurchasePage<DemandLine>> Available(Guid tenant, Guid company, Guid? after, CancellationToken ct)
    {
        var origins = Rows<PurchaseOrigin>(tenant, company);
        var rows = await Rows<PurchaseDemand>(tenant, company)
            .Where(d => (after == null || d.Id.CompareTo(after.Value) < 0) && !origins.Any(l => l.DemandId == d.Id))
            .OrderByDescending(d => d.Id).Take(26).ToArrayAsync(ct);
        return new(rows.Take(25).Select(row => Decode<DemandLine>(row.Content)).ToArray(),
            rows.Length > 25 ? rows[24].Id : null);
    }

    public Task<PurchasePage<PurchaseListEntry>> List(Guid tenant, Guid company, Guid? after, CancellationToken ct) =>
        Scope(tenant, company, "orders", _ => Purchases(tenant, company, after, ct), ct);

    private async Task<PurchasePage<PurchaseListEntry>> Purchases(Guid tenant, Guid company, Guid? after, CancellationToken ct)
    {
        var steps = Rows<PurchaseStep>(tenant, company);
        var rows = await (from order in Rows<PurchaseOrder>(tenant, company)
                          join step in steps on order.Id equals step.OrderId
                          join draft in steps on new { step.OrderId, step.Revision } equals new { draft.OrderId, draft.Revision }
                          where (after == null || order.Id.CompareTo(after.Value) < 0) && draft.Status == "draft" &&
                              !steps.Any(s => s.OrderId == order.Id && s.Sequence > step.Sequence)
                          orderby order.Id descending
                          select new { order.Id, order.Number, step.Status, draft.Content }).Take(26).ToArrayAsync(ct);
        var items = rows.Take(25).Select(row =>
        {
            var version = Decode<Change>(row.Content).Version ?? throw Unavailable();
            return new PurchaseListEntry(row.Id, row.Number, version.Supplier.Name, version.Kind, version.Lines.Length,
                version.Revision, row.Status, version.Net, version.OrderDate);
        });
        return new(items.ToArray(), rows.Length > 25 ? rows[24].Id : null);
    }
}
