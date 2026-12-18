using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.MovementRules;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook : IInboundStock
{
    private const string GoodsOrigin = "goods-receipt";

    private IQueryable<Warehouse> ReceivingSites(ModuleActor actor, Guid company, InboundLine line, bool writing)
    {
        if ((line.Warehouse == null) == (line.Project == null)) throw Invalid();
        var rows = Visible(actor.TenantId, company, actor, writing);
        if (line.Project == null) return rows.Where(w => w.Code == line.Warehouse);
        if (!actor.Can("projects.directory.read") || !actor.Can("crm.customers.read")) throw Forbidden();
        return rows.Where(w => w.Kind == "site" && w.Assignment == line.Project);
    }

    public Task<InboundPlace[]> Destinations(Guid tenant, Guid company, InboundLine line, CancellationToken ct) =>
        Scope(tenant, company, "read", async actor =>
        {
            var writable = ReceivingSites(actor, company, line, true);
            var sites = await ReceivingSites(actor, company, line, false).OrderBy(w => w.Code)
                .Select(w => new { Site = w, Write = writable.Any(b => b.Id == w.Id) }).ToArrayAsync(ct);
            if (sites.Length == 0) return Array.Empty<InboundPlace>();
            var codes = sites.Select(row => row.Site.Code).ToArray();
            var places = await SitePlaces(tenant, company, sites.Select(row => row.Site.Id).ToArray(), ct);
            var accounts = await Rows<StockAccount>(tenant, company)
                .Where(a => codes.Contains(a.Warehouse) && a.ProductId == line.ProductId && a.VariantId == line.VariantId &&
                    a.Unit == line.Unit && (line.AccountId == null || a.Id == line.AccountId))
                .ToDictionaryAsync(a => a.Warehouse, ct);
            var rule = line.VariantId is Guid variant ? await Tracking(tenant, company, variant, ct) : null;
            var options = new List<InboundPlace>();
            foreach (var row in sites)
            {
                var site = row.Site;
                if (!accounts.TryGetValue(site.Code, out var account) && line.VariantId.HasValue) continue;
                foreach (var place in places[site.Id])
                    options.Add(new(place.Id, account?.Id, site.Code, site.Name, site.Kind, place.Location,
                        place.Code, place.Name, row.Write, rule?.Serial == true, rule?.Batch == true));
            }
            return options.ToArray();
        }, ct);

    public Task<InboundPosting[]> Posted(Guid tenant, Guid company, Guid[] postingIds, CancellationToken ct) =>
        Scope(tenant, company, "read", async _ =>
            await Rows<StockEntry>(tenant, company).Where(e => postingIds.Contains(e.RequestId) && e.Digest == GoodsOrigin)
                .Select(e => new InboundPosting(e.RequestId, e.Sequence, e.Serial, e.Batch, e.ActorId, e.OccurredAt))
                .ToArrayAsync(ct), ct);

    public Task Book(Guid tenant, Guid company, InboundItem item, CancellationToken ct) =>
        Scope(tenant, company, "post", async actor =>
        {
            var line = item.Line;
            if (item.PostingId == Guid.Empty || item.Quantity <= 0m || item.Quantity > Maximum) throw Invalid();
            var balance = await Current(tenant, company, item.AccountId, ct);
            if (balance.Article.ProductId != line.ProductId || balance.Article.VariantId != line.VariantId ||
                balance.Unit != line.Unit || line.AccountId != null && balance.Id != line.AccountId) throw Conflict();
            var site = await ReceivingSites(actor, company, line, true)
                .SingleOrDefaultAsync(w => w.Code == balance.Warehouse, ct) ?? throw Forbidden();
            var serial = Label(item.Serial);
            var batch = Label(item.Batch);
            var prior = await Rows<StockEntry>(tenant, company).SingleOrDefaultAsync(e => e.RequestId == item.PostingId, ct);
            if (prior != null)
            {
                if (prior.Digest != GoodsOrigin || prior.AccountId != balance.Id || prior.PlaceId != item.PlaceId ||
                    prior.Delta != item.Quantity || prior.Serial != serial || prior.Batch != batch) throw Conflict();
                return true;
            }
            CheckLabels(await Tracking(tenant, company, balance.Article.VariantId, ct), serial, batch, item.Quantity);
            var reason = Text(item.Reference);
            var command = new PostStockEntry(item.PostingId, balance.Sequence, "in", Format(item.Quantity), reason,
                item.PlaceId, Serial: serial, Batch: batch, Unit: line.Unit);
            var entry = await PlaceEntry(actor, company, balance, site, command, item.Quantity, reason, ct);
            db.Add(entry with
            {
                Digest = GoodsOrigin, Serial = serial, Batch = batch,
                OriginVariant = serial != null ? balance.Article.VariantId : null
            });
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
}
