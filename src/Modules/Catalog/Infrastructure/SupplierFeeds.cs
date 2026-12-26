using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Catalog.CatalogRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

public sealed partial class CatalogService
{
    private sealed record FeedPlan(FeedItem Item, Product Product, Variant Variant, PriceBasis Basis,
        PackUnit Pack, bool AddBasis, PriceEdition Price);

    public Task<FeedReview> ImportSupply(Guid tenantId, SupplierFeed feed, Func<Task<FeedPartner>> supplier,
        Func<FeedReview, bool> approve, CancellationToken ct) =>
        ImportAttempt.Run(attempt => Pricing(tenantId, "feed", true, async actor =>
        {
            if (!actor.Owner || !CanEdit(actor)) throw Forbidden();
            if (feed.Articles.Length is 0 or > 3000 || feed.SupplierId == Guid.Empty || feed.Digest.Length != 64)
                throw Invalid();
            PricingRules.Date(feed.ValidFrom);
            PricingRules.Currency(feed.Currency);
            await db.LockSupplier(tenantId, feed.SupplierId, ct);
            var partner = await supplier();
            if (partner.Id != feed.SupplierId || partner.Number != Number(partner.Number)) throw Conflict();
            await DirectoryAction("feed", ct);
            await NumberLock(tenantId, ProductKind, ct);
            var series = (await DirectorySettings(tenantId, ct)).GetValueOrDefault(ProductKind);
            var maker = await Maker(tenantId, feed.ManufacturerId, ct);
            var group = await Group(tenantId, feed.GroupId, ct);
            var issues = new List<ArticleIssue>();
            if (feed.ExpectedSupplier != null && feed.ExpectedSupplier != partner.Number)
                issues.Add(new(0, "supplier-conflict"));
            var rows = NormalizeFeed(feed, issues);
            var batch = new PriceImport(tenantId, Guid.CreateVersion7(), partner.Number, feed.Digest,
                actor.UserId, DateTime.UtcNow);
            var plan = await PlanFeed(actor, feed, rows, batch, issues, ct);
            // Only newly created internal product keys count. Known supplier references and
            // manufacturer codes never move the counter, even if they look like internal keys.
            var created = plan.Where(x => x.Item.State == "new").Select(x => x.Product.Number).ToArray();
            var report = new FeedReview(partner, maker, group,
                issues.Count == 0 ? plan.Select(x => x.Item).ToArray() : [], issues.OrderBy(e => e.Line).ToArray(),
                issues.Count == 0 && created.Length > 0 ? Continuation(series, created) : null);
            if (issues.Count == 0 && plan.Any(p => p.Item.State != "same") && approve(report))
            {
                if (created.Length > 0) await CheckImportStand(tenantId, [ProductKind], ct);
                await attempt.Store(actor, () => WriteFeed(plan, batch, ct));
            }
            return report;
        }, ct), ct);

    private static List<FeedArticle> NormalizeFeed(SupplierFeed feed, List<ArticleIssue> issues)
    {
        var rows = new List<FeedArticle>();
        var numbers = new HashSet<string>();
        foreach (var article in feed.Articles)
        {
            try
            {
                var number = Number(article.Number);
                if (!numbers.Add(number)) issues.Add(new(article.Line, "ambiguous"));
                else if (article.ListPrice && string.IsNullOrEmpty(article.Discount))
                    issues.Add(new(article.Line, "discount-required"));
                else
                {
                    PricingRules.BaseQuantity(1m, article.Quantity);
                    var discount = PricingRules.Discount(article.ListPrice ? article.Discount : "0");
                    rows.Add(article with
                    {
                        Number = number, MakerNumber = Number(article.MakerNumber), Name = Text(article.Name, 160),
                        Unit = PricingRules.Code(article.Unit), Discount = PricingRules.DecimalText(discount),
                        Amount = PricingRules.DecimalText(PricingRules.Amount(article.Amount))
                    });
                }
            }
            catch (ModuleException e) when (e.Failure == Failure.Invalid)
            {
                issues.Add(new(article.Line, "invalid"));
            }
        }
        return rows;
    }

    private async Task<List<FeedPlan>> PlanFeed(ModuleActor actor, SupplierFeed feed, List<FeedArticle> articles,
        PriceImport batch, List<ArticleIssue> issues, CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var numbers = articles.Select(a => a.Number).ToArray();
        var makerNumbers = articles.Select(a => a.MakerNumber).ToArray();
        var matches = await (from s in db.Set<SupplierNumber>()
            join p in Products(tenant) on s.ProductId equals p.Id
            where s.TenantId == tenant && s.Supplier == batch.Supplier && numbers.Contains(s.Number)
            select new { s.Number, Product = p }).ToDictionaryAsync(x => x.Number, x => x.Product, ct);
        var occupied = await Products(tenant).Where(p => numbers.Contains(p.Number) ||
            p.ManufacturerId == feed.ManufacturerId && makerNumbers.Contains(p.MakerNumber))
            .Select(p => new { p.Number, p.ManufacturerId, p.MakerNumber }).ToArrayAsync(ct);
        var internalNumbers = occupied.Select(p => p.Number).ToHashSet();
        var makerKeys = occupied.Where(p => p.ManufacturerId == feed.ManufacturerId).Select(p => p.MakerNumber).ToHashSet();
        var products = matches.Values.Select(p => p.Id).ToArray();
        var variants = await Variants(tenant).Where(v => products.Contains(v.ProductId) && v.Code == "STD" && !v.Retired)
            .ToDictionaryAsync(v => v.ProductId, ct);
        var ids = variants.Values.Select(v => v.Id).ToArray();
        var bases = await db.Set<PriceBasis>().Where(b => b.TenantId == tenant && ids.Contains(b.VariantId))
            .ToDictionaryAsync(b => b.VariantId, ct);
        var series = db.Set<PriceEdition>().Where(p => p.TenantId == tenant && p.Kind == "purchase" &&
            p.Supplier == batch.Supplier);
        var prices = await series.Where(p => ids.Contains(p.VariantId) &&
            !series.Any(next => next.VariantId == p.VariantId && next.Revision > p.Revision))
            .ToDictionaryAsync(p => p.VariantId, ct);

        var plan = new List<FeedPlan>();
        foreach (var row in articles)
        {
            var known = matches.TryGetValue(row.Number, out var existing);
            if (!known && (internalNumbers.Contains(row.Number) || !makerKeys.Add(row.MakerNumber)))
            {
                issues.Add(new(row.Line, "article-conflict"));
                continue;
            }
            if (feed.StrictIdentity && existing != null && (existing.ManufacturerId != feed.ManufacturerId ||
                existing.GroupId != feed.GroupId || existing.MakerNumber != row.MakerNumber || existing.Name != row.Name))
            {
                issues.Add(new(row.Line, "article-conflict"));
                continue;
            }
            var product = existing ?? new Product(tenant, Guid.CreateVersion7(), row.Number, row.Name,
                feed.ManufacturerId, row.MakerNumber, feed.GroupId, 1);
            var variant = known ? variants.GetValueOrDefault(product.Id) :
                new Variant(tenant, Guid.CreateVersion7(), product.Id, "STD", "Standard", false);
            if (variant == null)
            {
                issues.Add(new(row.Line, "variant"));
                continue;
            }
            var prior = prices.GetValueOrDefault(variant.Id);
            var basis = bases.GetValueOrDefault(variant.Id);
            if (basis != null && (basis.Currency != feed.Currency || basis.Unit != row.Unit))
            {
                issues.Add(new(row.Line, "basis"));
                continue;
            }
            if (prior != null && prior.ValidFrom > feed.ValidFrom)
            {
                issues.Add(new(row.Line, "older"));
                continue;
            }
            var same = prior != null && prior.ValidFrom == feed.ValidFrom && prior.Quantity == row.Quantity &&
                prior.Pack == row.Unit && prior.Amount == PricingRules.Amount(row.Amount) &&
                prior.Discount == PricingRules.Discount(row.Discount);
            var state = !known ? "new" : same ? "same" : "price";
            var unit = basis ?? new PriceBasis(tenant, variant.Id, row.Unit, feed.Currency, actor.UserId, batch.OccurredAt);
            var pack = new PackUnit(tenant, variant.Id, row.Unit, 1m, actor.UserId, batch.OccurredAt);
            var terms = new PriceTerms(feed.ValidFrom, feed.Currency, row.Unit, row.Quantity, row.Amount, row.Discount);
            var kind = row.ListPrice ? "Liste" : "Netto";
            var group = row.DiscountGroup.Length > 0 ? " · RG " + row.DiscountGroup : "";
            var reason = $"{feed.Source} · Zeile {row.Line} · {kind}{group}";
            var price = CreatePrice(actor, "purchase", batch.Supplier, unit, pack, terms, reason, prior, null, batch.Id);
            var item = new FeedItem(row, product.Number, product.Name, known ? product.Revision : 0,
                prior?.Revision ?? 0, state, PricingRules.View(price, unit, pack).UnitNet);
            plan.Add(new(item, product, variant, unit, pack, basis == null, price));
        }
        return plan;
    }

    private async Task WriteFeed(List<FeedPlan> plan, PriceImport batch, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('craftos.price_scope','units',true)", ct);
        foreach (var entry in plan)
        {
            if (entry.Item.State == "new")
            {
                var id = entry.Product.Id;
                db.AddRange(entry.Product, entry.Variant,
                    new SupplierNumber(batch.TenantId, batch.Supplier, entry.Item.Article.Number, id),
                    new CatalogChange(batch.TenantId, id, 1, "product.add", batch.ActorId, batch.OccurredAt));
            }
            if (entry.AddBasis) db.AddRange(entry.Basis, entry.Pack);
        }
        await db.SaveChangesAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('craftos.price_scope','feed',true)", ct);
        db.Add(batch);
        db.AddRange(plan.Where(p => p.Item.State != "same").Select(p => p.Price));
        await db.SaveChangesAsync(ct);
    }
}
