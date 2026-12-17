using System.Data;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Catalog.CatalogRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

public sealed partial class CatalogService : ICatalogTransfers
{
    private const int TransferLimit = 200;

    public Task<ArticleExport> ExportArticles(Guid tenantId, Guid? after, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "catalog.read", a => a.Owner && CanRead(a), async _ =>
        {
            var query = Products(tenantId);
            if (after is Guid cursor) query = query.Where(p => p.Id.CompareTo(cursor) > 0);
            var records = await (from p in query
                                 join m in db.Set<Manufacturer>() on p.ManufacturerId equals m.Id
                                 join g in db.Set<ArticleGroup>() on p.GroupId equals g.Id
                                 where m.TenantId == tenantId && g.TenantId == tenantId
                                 orderby p.Id
                                 select new
                                 {
                                     p.Id, Row = new ArticleRecord(0, p.Number, p.Name,
                                         m.Number, m.Name, p.MakerNumber, g.Number, g.Name)
                                 }).Take(TransferLimit + 1).ToArrayAsync(ct);
            return new ArticleExport(records.Take(TransferLimit).Select(x => x.Row).ToArray(),
                records.Length > TransferLimit ? records[TransferLimit - 1].Id : null);
        }, ct);

    private static ArticleRecord NormalizeArticle(ArticleRecord row) =>
        new(row.Line, Number(row.Number), Text(row.Name, 160), Number(row.Manufacturer), Text(row.ManufacturerName, 160),
            Number(row.MakerNumber), Number(row.Group), Text(row.GroupName, 160));

    public Task<ArticleImport> ImportArticles(Guid tenantId, ArticleRecord[] rows,
        Func<ArticleImport, bool> approve, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "catalog.edit", a => a.Owner && CanEdit(a), async actor =>
        {
            if (rows.Length is 0 or > TransferLimit) throw Invalid();
            var issues = new List<ArticleIssue>();
            var plan = new List<ArticleRecord>();
            var numbers = new HashSet<string>();
            var keys = new HashSet<(string, string)>();
            foreach (var input in rows)
            {
                try
                {
                    var row = NormalizeArticle(input);
                    if (!numbers.Add(row.Number) || !keys.Add((row.Manufacturer, row.MakerNumber)))
                        issues.Add(new(row.Line, "ambiguous"));
                    else plan.Add(row);
                }
                catch (ModuleException e) when (e.Failure == Failure.Invalid)
                {
                    issues.Add(new(input.Line, "invalid"));
                }
            }
            if (issues.Count > 0) return new ArticleImport(0, 0, 0, 0, issues.ToArray());

            var makerNumbers = plan.Select(r => r.Manufacturer).Distinct().ToArray();
            var groupNumbers = plan.Select(r => r.Group).Distinct().ToArray();
            var makers = await db.Set<Manufacturer>().Where(m => m.TenantId == tenantId &&
                makerNumbers.Contains(m.Number)).ToDictionaryAsync(m => m.Number, ct);
            var groups = await db.Set<ArticleGroup>().Where(g => g.TenantId == tenantId &&
                groupNumbers.Contains(g.Number)).ToDictionaryAsync(g => g.Number, ct);
            var newMakers = new List<Manufacturer>();
            var newGroups = new List<ArticleGroup>();
            var products = new List<Product>();
            foreach (var row in plan)
            {
                if (!makers.TryGetValue(row.Manufacturer, out var maker))
                {
                    maker = new(tenantId, Guid.CreateVersion7(), row.Manufacturer, row.ManufacturerName);
                    makers.Add(row.Manufacturer, maker);
                    newMakers.Add(maker);
                }
                if (!groups.TryGetValue(row.Group, out var group))
                {
                    group = new(tenantId, Guid.CreateVersion7(), row.Group, row.GroupName);
                    groups.Add(row.Group, group);
                    newGroups.Add(group);
                }
                if (maker.Name != row.ManufacturerName || group.Name != row.GroupName)
                {
                    issues.Add(new(row.Line, "directory-conflict"));
                    continue;
                }

                var byNumber = await Products(tenantId).SingleOrDefaultAsync(p => p.Number == row.Number, ct);
                var byMaker = await Products(tenantId).SingleOrDefaultAsync(p =>
                    p.ManufacturerId == maker.Id && p.MakerNumber == row.MakerNumber, ct);
                if (byNumber is null && byMaker is null)
                    products.Add(new(tenantId, Guid.CreateVersion7(), row.Number, row.Name,
                        maker.Id, row.MakerNumber, group.Id, 1));
                else if (byNumber is null || byMaker is null || byNumber.Id != byMaker.Id ||
                    byNumber.Name != row.Name || byNumber.GroupId != group.Id)
                    issues.Add(new(row.Line, "article-conflict"));
            }
            if (issues.Count > 0) return new ArticleImport(0, 0, 0, 0, issues.ToArray());
            var result = new ArticleImport(products.Count, rows.Length - products.Count, newMakers.Count, newGroups.Count, []);
            if (approve(result))
            {
                void Audit(Guid id, string action) =>
                    db.Add(new CatalogChange(tenantId, id, 1, action, actor.UserId, DateTime.UtcNow));
                db.AddRange(newMakers);
                db.AddRange(newGroups);
                db.AddRange(products);
                foreach (var maker in newMakers) Audit(maker.Id, "manufacturer.add");
                foreach (var group in newGroups) Audit(group.Id, "group.add");
                foreach (var product in products)
                {
                    db.Add(new Variant(tenantId, Guid.CreateVersion7(), product.Id, "STD", "Standard", false));
                    Audit(product.Id, "product.add");
                }
                await db.SaveChangesAsync(ct);
            }
            return result;
        }, ct, IsolationLevel.Serializable);
}
