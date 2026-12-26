using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Catalog.CatalogRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

public sealed partial class CatalogService(CatalogDbContext db, ITenantGate gate) : IProductCatalog
{
    private static bool CanRead(ModuleActor actor) => actor.Can("catalog.products.read");
    private static bool CanEdit(ModuleActor actor) => CanRead(actor) && actor.Can("catalog.products.edit");
    private static bool CanApprove(ModuleActor actor) => CanEdit(actor) && actor.Can("catalog.substitutes.approve");

    private Task<T> Query<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "catalog.read", CanRead, action, ct);

    private Task<T> Edit<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "catalog.edit", CanEdit, action, ct);

    private async Task Record(ModuleActor actor, Guid subject, long revision, string action, CancellationToken ct)
    {
        db.Add(new CatalogChange(actor.TenantId, subject, revision, action, actor.UserId, DateTime.UtcNow));
        await db.SaveChangesAsync(ct);
    }

    public Task<CatalogPage<DirectoryItem>> Directory(Guid tenantId, bool makers, Guid? after, CancellationToken ct) =>
        Query(tenantId, async _ =>
        {
            var rows = makers
                ? await db.Set<Manufacturer>().Where(m => m.TenantId == tenantId && (after == null || m.Id.CompareTo(after.Value) > 0))
                    .OrderBy(m => m.Id).Take(26).Select(m => new DirectoryItem(m.Id, m.Number, m.Name)).ToArrayAsync(ct)
                : await db.Set<ArticleGroup>().Where(g => g.TenantId == tenantId && (after == null || g.Id.CompareTo(after.Value) > 0))
                    .OrderBy(g => g.Id).Take(26).Select(g => new DirectoryItem(g.Id, g.Number, g.Name)).ToArrayAsync(ct);
            return new CatalogPage<DirectoryItem>(rows.Take(25).ToArray(), rows.Length > 25 ? rows[24].Id : null);
        }, ct);

    public Task<DirectoryItem> Register(Guid tenantId, bool maker, RegisterEntry input, CancellationToken ct) =>
        CreateNumbered(tenantId, maker ? MakerKind : GroupKind, input.Number, input.RequestId, input.SettingsRevision,
            input, id => maker ? Maker(tenantId, id, ct) : Group(tenantId, id, ct), async (actor, number) =>
        {
            var item = new DirectoryItem(Guid.CreateVersion7(), number, Text(input.Name, 160));
            if (maker) db.Add(new Manufacturer(tenantId, item.Id, item.Number, item.Name));
            else db.Add(new ArticleGroup(tenantId, item.Id, item.Number, item.Name));
            await Record(actor, item.Id, 1, maker ? "manufacturer.add" : "group.add", ct);
            return item;
        }, ct);

    private async Task<DirectoryItem> Group(Guid tenantId, Guid groupId, CancellationToken ct) =>
        await db.Set<ArticleGroup>().Where(g => g.TenantId == tenantId && g.Id == groupId)
            .Select(g => new DirectoryItem(g.Id, g.Number, g.Name)).SingleOrDefaultAsync(ct) ?? throw Missing();

    private async Task<DirectoryItem> Maker(Guid tenantId, Guid makerId, CancellationToken ct) =>
        await db.Set<Manufacturer>().Where(m => m.TenantId == tenantId && m.Id == makerId)
            .Select(m => new DirectoryItem(m.Id, m.Number, m.Name)).SingleOrDefaultAsync(ct) ?? throw Missing();

    private Task<FeatureType[]> Definitions(Guid tenantId, Guid groupId, CancellationToken ct) =>
        db.Set<Feature>().Where(f => f.TenantId == tenantId && f.GroupId == groupId).OrderBy(f => f.Code)
            .Select(f => new FeatureType(f.Id, f.Code, f.Name, f.Kind)).ToArrayAsync(ct);

    public Task<FeatureType[]> Features(Guid tenantId, Guid groupId, CancellationToken ct) =>
        Query(tenantId, async _ =>
        {
            await Group(tenantId, groupId, ct);
            return await Definitions(tenantId, groupId, ct);
        }, ct);

    public Task<FeatureType> Define(Guid tenantId, Guid groupId, NewFeature input, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "catalog.edit", CanEdit, async actor =>
        {
            if (input.Kind is not ("text" or "decimal" or "boolean")) throw Invalid();
            await Group(tenantId, groupId, ct);
            if (await db.Set<Feature>().CountAsync(f => f.TenantId == tenantId && f.GroupId == groupId, ct) >= 64)
                throw Conflict();
            var feature = new Feature(tenantId, Guid.CreateVersion7(), groupId, Number(input.Code), Text(input.Name, 80), input.Kind);
            db.Add(feature);
            await Record(actor, feature.Id, 1, "feature.add", ct);
            return new FeatureType(feature.Id, feature.Code, feature.Name, feature.Kind);
        }, ct, System.Data.IsolationLevel.Serializable);

    private IQueryable<Product> Products(Guid tenantId) => db.Set<Product>().Where(p => p.TenantId == tenantId);

    public Task<ProductPage> Search(Guid tenantId, SearchProducts input, CancellationToken ct) =>
        Query(tenantId, async actor =>
        {
            var query = Products(tenantId);
            if (input.GroupId is Guid groupId) query = query.Where(p => p.GroupId == groupId);
            if (input.After is Guid after) query = query.Where(p => p.Id.CompareTo(after) > 0);
            if (input.Term is not null)
            {
                var term = Text(input.Term, 160).ToUpperInvariant();
                query = query.Where(p => p.Number.StartsWith(term) || p.Name.ToUpper().Contains(term));
            }
            var rows = await query.OrderBy(p => p.Id).Take(26)
                .Select(p => new ProductRow(p.Id, p.Number, p.Name, p.Revision)).ToArrayAsync(ct);
            var media = actor.Can("documents.catalog.read");
            var assets = actor.Can("assets.components.read") && actor.Can("crm.customers.read") && actor.Can("crm.properties.read");
            return new ProductPage(rows.Take(25).ToArray(), rows.Length > 25 ? rows[24].Id : null,
                new CatalogRights(CanEdit(actor), CanApprove(actor), media, media && actor.Can("documents.catalog.edit"),
                    assets, assets && actor.Can("assets.components.edit"), actor.Can("catalog.assemblies.read"),
                    actor.Can("purchasing.orders.test") && actor.Can("purchasing.orders.read") &&
                    actor.Can("purchasing.orders.edit") && actor.Can("purchasing.suppliers.read") &&
                    actor.Can("purchasing.agreements.read") && actor.Can("catalog.purchase.read")));
        }, ct);

    public Task<ProductView> Find(Guid tenantId, LookupNumber input, CancellationToken ct) =>
        Query(tenantId, async _ =>
        {
            var key = Number(input.Number);
            var partner = input.Partner is null ? null : Number(input.Partner);
            var query = Products(tenantId);
            var matches = input.Kind switch
            {
                "internal" when partner is null => query.Where(p => p.Number == key),
                "manufacturer" when partner is not null => query.Where(p => p.MakerNumber == key &&
                    db.Set<Manufacturer>().Any(m => m.TenantId == tenantId && m.Number == partner && m.Id == p.ManufacturerId)),
                "supplier" when partner is not null => query.Where(p => db.Set<SupplierNumber>().Any(s =>
                    s.TenantId == tenantId && s.Supplier == partner && s.Number == key && s.ProductId == p.Id)),
                _ => throw Invalid()
            };
            return await View(await matches.SingleOrDefaultAsync(ct) ?? throw Missing(), ct);
        }, ct);

    private async Task<Product> Current(Guid tenantId, Guid id, long revision, CancellationToken ct)
    {
        var product = await Products(tenantId).SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw Missing();
        if (revision != product.Revision) throw Conflict();
        return product;
    }

    public Task<ProductView> Read(Guid tenantId, Guid id, CancellationToken ct) =>
        Query(tenantId, async _ => await View(await Products(tenantId).SingleOrDefaultAsync(p => p.Id == id, ct)
            ?? throw Missing(), ct), ct);

    private async Task<ProductView> View(Product product, CancellationToken ct)
    {
        var tenantId = product.TenantId;
        var id = product.Id;
        var definitions = await Definitions(tenantId, product.GroupId, ct);
        var values = await db.Set<FeatureValue>().Where(v => v.TenantId == tenantId && v.ProductId == id)
            .ToDictionaryAsync(v => v.FeatureId, v => v.Value, ct);
        var suppliers = await db.Set<SupplierNumber>().Where(s => s.TenantId == tenantId && s.ProductId == id)
            .OrderBy(s => s.Supplier).Select(s => new SupplyCode(s.Supplier, s.Number)).ToArrayAsync(ct);
        var variants = await db.Set<Variant>().Where(v => v.TenantId == tenantId && v.ProductId == id)
            .OrderBy(v => v.Code).Select(v => new VariantRow(v.Id, v.ProductId, v.Code, v.Name, v.Retired)).ToArrayAsync(ct);
        var links = await (from v in db.Set<Variant>()
                           join s in db.Set<Substitute>() on v.Id equals s.VariantId
                           join target in db.Set<Variant>() on s.TargetId equals target.Id
                           join p in Products(tenantId) on target.ProductId equals p.Id
                           where s.TenantId == tenantId && target.TenantId == tenantId && v.TenantId == tenantId && v.ProductId == id
                           orderby v.Code, p.Number, target.Code
                           select new Substitution(v.Id, new ProductLink(target.Id, p.Number, target.Code, target.Name, target.Retired),
                               s.Kind)).ToArrayAsync(ct);
        return new ProductView(new ProductRow(id, product.Number, product.Name, product.Revision),
            await Maker(tenantId, product.ManufacturerId, ct), product.MakerNumber, await Group(tenantId, product.GroupId, ct),
            definitions.Select(d => new ProductFeature(d, values.GetValueOrDefault(d.Id))).ToArray(), suppliers, variants, links);
    }

    private async Task SetDetails(Product product, SetFeature[]? features, SupplyCode[]? suppliers, CancellationToken ct)
    {
        var tenantId = product.TenantId;
        var codes = Suppliers(suppliers);
        if (codes.Length != 0 && await db.Set<SupplierNumber>().CountAsync(s =>
            s.TenantId == tenantId && s.ProductId == product.Id, ct) + codes.Length > 64) throw Conflict();
        foreach (var code in codes)
            db.Add(new SupplierNumber(tenantId, code.Supplier!, code.Number!, product.Id));
        if (features is null or { Length: 0 }) return;
        if (features.Length > 64 || features.Any(f => f is null) ||
            features.Select(f => f.FeatureId).Distinct().Count() != features.Length) throw Invalid();
        var definitions = (await Definitions(tenantId, product.GroupId, ct)).ToDictionary(d => d.Id);
        var values = await db.Set<FeatureValue>().Where(v => v.TenantId == tenantId && v.ProductId == product.Id)
            .ToDictionaryAsync(v => v.FeatureId, ct);
        foreach (var feature in features)
        {
            if (!definitions.TryGetValue(feature.FeatureId, out var type)) throw Invalid();
            var value = CatalogRules.FeatureValue(type.Kind, feature.Value);
            if (values.TryGetValue(feature.FeatureId, out var existing))
                db.Entry(existing).Property(v => v.Value).CurrentValue = value;
            else db.Add(new FeatureValue(tenantId, product.Id, product.GroupId, feature.FeatureId, value));
        }
    }

    private async Task<ProductView> ReplayProduct(Guid tenantId, Guid id, CancellationToken ct)
    {
        // Direct allocation reads after its advisory lock. Hold the root while loading the
        // associated data so a concurrent edit cannot mix an old revision with new details.
        var product = await db.Set<Product>().FromSql($"""
            SELECT * FROM catalog.product WHERE tenant_id={tenantId} AND id={id} FOR SHARE
            """).SingleOrDefaultAsync(ct) ?? throw Conflict();
        return await View(product, ct);
    }

    public Task<ProductView> Add(Guid tenantId, NewProduct input, CancellationToken ct) =>
        CreateNumbered(tenantId, ProductKind, input.Number, input.RequestId, input.SettingsRevision, input,
            id => ReplayProduct(tenantId, id, ct), async (actor, number) =>
        {
            await Group(tenantId, input.GroupId, ct);
            await Maker(tenantId, input.ManufacturerId, ct);
            var product = new Product(tenantId, Guid.CreateVersion7(), number, Text(input.Name, 160),
                input.ManufacturerId, Number(input.MakerNumber), input.GroupId, 1);
            db.Add(product);
            db.Add(new Variant(tenantId, Guid.CreateVersion7(), product.Id, "STD", "Standard", false));
            await SetDetails(product, input.Features, input.Suppliers, ct);
            await Record(actor, product.Id, product.Revision, "product.add", ct);
            return await View(product, ct);
        }, ct);

    private async Task<ProductView> Save(ModuleActor actor, Product product, string action, CancellationToken ct)
    {
        db.Entry(product).Property(p => p.Revision).CurrentValue = checked(product.Revision + 1);
        await Record(actor, product.Id, product.Revision, action, ct);
        return await View(product, ct);
    }

    public Task<ProductView> Change(Guid tenantId, Guid id, ChangeProduct input, CancellationToken ct) =>
        Edit(tenantId, async actor =>
        {
            var product = await Current(tenantId, id, input.Revision, ct);
            db.Entry(product).Property(p => p.Name).CurrentValue = Text(input.Name, 160);
            await SetDetails(product, input.Features, input.AddSuppliers, ct);
            return await Save(actor, product, "product.change", ct);
        }, ct);
}
