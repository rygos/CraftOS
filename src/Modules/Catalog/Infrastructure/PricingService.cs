using System.Data;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Catalog.PricingRules;

namespace CraftOS.Catalog;

public sealed partial class CatalogService : ICatalogPricing
{
    private static PriceRights Rights(ModuleActor actor)
    {
        var sale = actor.Can("catalog.sale.read");
        var purchase = actor.Can("catalog.purchase.read");
        var edit = purchase && actor.Can("catalog.purchase.edit");
        return new PriceRights(CanEdit(actor), sale, sale && actor.Can("catalog.sale.edit"),
            purchase, edit, edit && actor.Can("catalog.purchase.import"));
    }

    private static bool Access(ModuleActor actor, string scope, bool edit)
    {
        if (!CanRead(actor)) return false;
        var rights = Rights(actor);
        return scope switch
        {
            "units" => !edit || rights.EditUnits,
            "sale" => edit ? rights.EditSale : rights.ReadSale,
            "purchase" => edit ? rights.EditPurchase : rights.ReadPurchase,
            "feed" => rights.ImportPurchase,
            _ => false
        };
    }

    private Task<T> Pricing<T>(Guid tenantId, string scope, bool edit, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, edit ? "catalog.edit" : "catalog.read", a => Access(a, scope, edit),
            async actor =>
            {
                await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.price_scope', {scope}, true)", ct);
                return await action(actor);
            }, ct, edit ? IsolationLevel.Serializable : IsolationLevel.RepeatableRead);

    private Task<PriceBasis?> Basis(Guid tenantId, Guid variantId, CancellationToken ct) =>
        db.Set<PriceBasis>().SingleOrDefaultAsync(b => b.TenantId == tenantId && b.VariantId == variantId, ct);

    private IQueryable<PackUnit> Packs(Guid tenantId, Guid variantId) =>
        db.Set<PackUnit>().Where(p => p.TenantId == tenantId && p.VariantId == variantId);

    private async Task<Variant> PriceVariant(Guid tenantId, Guid variantId, bool write, CancellationToken ct)
    {
        var variant = await Variants(tenantId).SingleOrDefaultAsync(v => v.Id == variantId, ct) ?? throw Missing();
        if (write && variant.Retired) throw Conflict();
        return variant;
    }

    private async Task<PriceSetup> Options(ModuleActor actor, Variant variant, CancellationToken ct)
    {
        var tenantId = actor.TenantId;
        var basis = await Basis(tenantId, variant.Id, ct);
        var packs = await Packs(tenantId, variant.Id).OrderBy(p => p.Code).ToArrayAsync(ct);
        var rights = Rights(actor);
        var suppliers = rights.ReadPurchase
            ? await db.Set<SupplierNumber>().Where(s => s.TenantId == tenantId && s.ProductId == variant.ProductId)
                .OrderBy(s => s.Supplier).Select(s => new SupplyCode(s.Supplier, s.Number)).ToArrayAsync(ct)
            : [];
        return new PriceSetup(variant.Id, basis?.Unit, basis?.Currency,
            packs.Select(p => new PackView(p.Code, DecimalText(p.Factor))).ToArray(), suppliers, rights);
    }

    public Task<PriceSetup> Setup(Guid tenantId, Guid variantId, CancellationToken ct) =>
        Pricing(tenantId, "units", false, async actor => await Options(actor,
            await PriceVariant(tenantId, variantId, false, ct), ct), ct);

    public Task<PriceSetup> Configure(Guid tenantId, Guid variantId, NewBasis input, CancellationToken ct) =>
        Pricing(tenantId, "units", true, async actor =>
        {
            var variant = await PriceVariant(tenantId, variantId, true, ct);
            if (await Basis(tenantId, variantId, ct) != null) throw Conflict();
            var unit = Code(input.Unit);
            var now = DateTime.UtcNow;
            db.Add(new PriceBasis(tenantId, variantId, unit, Currency(input.Currency), actor.UserId, now));
            db.Add(new PackUnit(tenantId, variantId, unit, 1m, actor.UserId, now));
            await db.SaveChangesAsync(ct);
            return await Options(actor, variant, ct);
        }, ct);

    public Task<PriceSetup> AddPack(Guid tenantId, Guid variantId, NewPack input, CancellationToken ct) =>
        Pricing(tenantId, "units", true, async actor =>
        {
            var variant = await PriceVariant(tenantId, variantId, true, ct);
            if (await Basis(tenantId, variantId, ct) == null || await Packs(tenantId, variantId).CountAsync(ct) >= 64)
                throw Conflict();
            db.Add(new PackUnit(tenantId, variantId, Code(input.Code), Factor(input.Factor), actor.UserId, DateTime.UtcNow));
            await db.SaveChangesAsync(ct);
            return await Options(actor, variant, ct);
        }, ct);

    private IQueryable<PriceEdition> Editions(Guid tenantId, Guid variantId, string kind) =>
        db.Set<PriceEdition>().Where(p => p.TenantId == tenantId && p.VariantId == variantId && p.Kind == kind);

    private async Task<(PriceEdition Edition, PriceBasis Basis, PackUnit Pack)> Prepare(ModuleActor actor,
        Guid variantId, string kind, string supplier, PriceTerms? terms, string? reason,
        long? expected, Guid? importId, CancellationToken ct)
    {
        if (terms is null || expected < 0) throw Invalid();
        var tenantId = actor.TenantId;
        var basis = await Basis(tenantId, variantId, ct) ?? throw Conflict();
        var code = Code(terms.Pack);
        var pack = await Packs(tenantId, variantId).SingleOrDefaultAsync(p => p.Code == code, ct) ?? throw Invalid();
        var series = Editions(tenantId, variantId, kind).Where(e => e.Supplier == supplier);
        var previous = await series.OrderByDescending(e => e.Revision).FirstOrDefaultAsync(ct);
        var row = CreatePrice(actor, kind, supplier, basis, pack, terms, reason, previous, expected, importId);
        db.Add(row);
        return (row, basis, pack);
    }

    private static PriceEdition CreatePrice(ModuleActor actor, string kind, string supplier, PriceBasis basis,
        PackUnit pack, PriceTerms terms, string? reason, PriceEdition? previous, long? expected, Guid? importId)
    {
        if (Currency(terms.Currency) != basis.Currency) throw Invalid();
        BaseQuantity(pack.Factor, terms.Quantity);
        if (expected is long version && version != (previous?.Revision ?? 0)) throw Conflict();
        var date = Date(terms.ValidFrom);
        if (previous != null && date < previous.ValidFrom) throw Conflict();
        return new PriceEdition(actor.TenantId, Guid.CreateVersion7(), basis.VariantId, kind, supplier,
            (previous?.Revision ?? 0) + 1, date, pack.Code, terms.Quantity, Amount(terms.Amount), Discount(terms.Discount),
            PricingRules.Rule, CatalogRules.Text(reason, 160), importId, actor.UserId, DateTime.UtcNow);
    }

    public Task<PriceView> Publish(Guid tenantId, Guid variantId, PublishPrice input, CancellationToken ct) =>
        Pricing(tenantId, Kind(input.Kind), true, async actor =>
        {
            var variant = await PriceVariant(tenantId, variantId, true, ct);
            var kind = Kind(input.Kind);
            var supplier = Supplier(kind, input.Supplier);
            if (kind == "purchase" && !await db.Set<SupplierNumber>().AnyAsync(s =>
                s.TenantId == tenantId && s.ProductId == variant.ProductId && s.Supplier == supplier, ct)) throw Missing();
            var (edition, basis, pack) = await Prepare(actor, variantId, kind, supplier, input.Terms, input.Reason,
                input.Revision, null, ct);
            await db.SaveChangesAsync(ct);
            await db.Entry(edition).ReloadAsync(ct);
            return PricingRules.View(edition, basis, pack);
        }, ct);

    private async Task<PriceView[]> Views(Guid tenantId, Guid variantId, PriceEdition[] editions, CancellationToken ct)
    {
        if (editions.Length == 0) return [];
        var basis = await Basis(tenantId, variantId, ct) ?? throw Conflict();
        var packs = await Packs(tenantId, variantId).ToDictionaryAsync(p => p.Code, ct);
        return editions.Select(row => PricingRules.View(row, basis, packs[row.Pack])).ToArray();
    }

    public Task<PricePage> History(Guid tenantId, Guid variantId, string kind, string? supplier, long? beforeRevision,
        CancellationToken ct) =>
        Pricing(tenantId, Kind(kind), false, async _ =>
        {
            if (beforeRevision <= 0) throw Invalid();
            await PriceVariant(tenantId, variantId, false, ct);
            var partner = Supplier(kind, supplier);
            var rows = Editions(tenantId, variantId, kind).Where(e => e.Supplier == partner);
            if (beforeRevision is long cursor) rows = rows.Where(p => p.Revision < cursor);
            var page = await rows.OrderByDescending(e => e.Revision).Take(26).ToArrayAsync(ct);
            return new PricePage(await Views(tenantId, variantId, page.Take(25).ToArray(), ct),
                page.Length > 25 ? page[24].Revision : null);
        }, ct);

    public Task<PriceComparison> Compare(Guid tenantId, Guid variantId, string kind, DateOnly on, CancellationToken ct) =>
        Pricing(tenantId, Kind(kind), false, async _ =>
        {
            Date(on);
            await PriceVariant(tenantId, variantId, false, ct);
            var effective = await Editions(tenantId, variantId, kind).Where(p => p.ValidFrom <= on)
                .GroupBy(e => e.Supplier).Select(g => g.OrderByDescending(e => e.ValidFrom)
                    .ThenByDescending(e => e.Revision).First()).ToArrayAsync(ct);
            if (effective.Length == 0) return new PriceComparison(on, []);
            var basis = await Basis(tenantId, variantId, ct) ?? throw Conflict();
            var packs = await Packs(tenantId, variantId).ToDictionaryAsync(p => p.Code, ct);
            decimal Quantity(PriceEdition row) => BaseQuantity(packs[row.Pack].Factor, row.Quantity);
            Array.Sort(effective, (a, b) =>
            {
                var comparison = PricingRules.Compare(Net(a.Amount, a.Discount), Quantity(a),
                    Net(b.Amount, b.Discount), Quantity(b));
                return comparison != 0 ? comparison : StringComparer.Ordinal.Compare(a.Supplier, b.Supplier);
            });
            return new PriceComparison(on, effective.Select(e => PricingRules.View(e, basis, packs[e.Pack])).ToArray());
        }, ct);
}
