using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook : IStockCounts
{
    private const string CountOrigin = "stock-count";

    private static bool CanCount(ModuleActor actor) =>
        actor.Can("inventory.counts.read") && actor.Can("inventory.counts.record");

    private static bool CanDecide(ModuleActor actor) => actor.Can("inventory.counts.read") &&
        actor.Can("inventory.counts.approve") && actor.Can("inventory.stock.post");

    private async Task<Warehouse> CountSite(ModuleActor actor, Guid company, Guid warehouse, bool write,
        CancellationToken ct) =>
        await Visible(actor.TenantId, company, actor, write).SingleOrDefaultAsync(w => w.Id == warehouse, ct)
            ?? throw Missing();

    private IQueryable<CountStep> LatestCounts(Guid tenant, Guid company, Guid warehouse)
    {
        var rows = Rows<CountStep>(tenant, company).Where(e => e.WarehouseId == warehouse);
        return rows.Where(e => !rows.Any(next => next.CountId == e.CountId && next.Revision > e.Revision));
    }

    private static CountEvent Event(CountStep row) =>
        new(row.Revision, row.Sequence, Format(row.Expected), Format(row.Counted), Format(row.Counted - row.Expected),
            row.Action, row.Reason, row.Posting, row.ActorId, row.OccurredAt);

    private static bool Closed(CountStep row) => row.Expected == row.Counted || row.Action is "approve" or "reject";

    private static CountRow ToRow(CountStep row, StockArticle article, string unit) =>
        new(row.CountId, row.AccountId, row.PlaceId, article, unit, row.Serial, row.Batch, Event(row), Closed(row));

    public Task<CountPage> Counts(Guid tenant, Guid company, Guid warehouse, bool closed, Guid? after,
        CancellationToken ct) =>
        Scope(tenant, company, "counts", async actor =>
        {
            if (after == Guid.Empty) throw Invalid();
            var site = await CountSite(actor, company, warehouse, false, ct);
            var write = await Visible(tenant, company, actor, true).AnyAsync(w => w.Id == site.Id, ct);
            var query = from step in LatestCounts(tenant, company, warehouse)
                        join account in Rows<StockAccount>(tenant, company) on step.AccountId equals account.Id
                        where (step.Expected == step.Counted || step.Action == "approve" || step.Action == "reject") == closed &&
                            (after == null || step.CountId.CompareTo(after.Value) < 0)
                        orderby step.CountId descending
                        select new { Step = step, Account = account };
            var page = await query.Take(26).ToArrayAsync(ct);
            var items = page.Take(25).Select(r =>
            {
                var a = r.Account;
                return ToRow(r.Step, new(a.ProductId, a.VariantId, a.Number, a.Name, a.Variant), a.Unit);
            }).ToArray();
            return new CountPage(items, page.Length > 25 ? items[^1].Id : null,
                write && CanCount(actor), write && CanDecide(actor));
        }, ct);

    private IQueryable<CountStep> CountHistory(Guid tenant, Guid company, Guid warehouse, Guid id) =>
        Rows<CountStep>(tenant, company).Where(s => s.WarehouseId == warehouse && s.CountId == id);

    private async Task<CountStep> LastCount(Guid tenant, Guid company, Guid warehouse, Guid id, CancellationToken ct) =>
        await CountHistory(tenant, company, warehouse, id).OrderByDescending(s => s.Revision).FirstOrDefaultAsync(ct)
            ?? throw Missing();

    public Task<CountFile> Count(Guid tenant, Guid company, Guid warehouse, Guid id, long? before, CancellationToken ct) =>
        Scope(tenant, company, "counts", async actor =>
        {
            if (before is < 2) throw Invalid();
            await CountSite(actor, company, warehouse, false, ct);
            return await CountDetails(actor, company, warehouse, id, before, ct);
        }, ct);

    private async Task<CountFile> CountDetails(ModuleActor actor, Guid company, Guid warehouse, Guid id,
        long? before, CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var last = await LastCount(tenant, company, warehouse, id, ct);
        var history = CountHistory(tenant, company, warehouse, id);
        var rows = await history.Where(s => before == null || s.Revision < before).OrderByDescending(s => s.Revision)
            .Take(26).ToArrayAsync(ct);
        var active = !Closed(last) && await Visible(tenant, company, actor, true).AnyAsync(w => w.Id == warehouse, ct);
        var own = await history.AnyAsync(s => (s.Action == "count" || s.Action == "recount") && s.ActorId == actor.UserId, ct);
        var balance = await Current(tenant, company, last.AccountId, ct);
        var tracking = await Tracking(tenant, company, balance.Article.VariantId, ct);
        var sameRule = (tracking?.Revision ?? 0) == last.Tracking;
        return new CountFile(ToRow(last, balance.Article, balance.Unit), balance.Sequence,
            !Closed(last) && (last.Sequence != balance.Sequence || !sameRule), active && CanCount(actor) && sameRule,
            active && !own && CanDecide(actor), own, rows.Take(25).Select(Event).ToArray(),
            rows.Length > 25 ? rows[24].Revision : null);
    }
}
