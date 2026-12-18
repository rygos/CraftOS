using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.CountRules;
using static CraftOS.Inventory.MovementRules;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook
{
    public Task<CountLabel> Scan(Guid tenant, Guid company, Guid warehouse, ScanPlace input, CancellationToken ct) =>
        Scope(tenant, company, "counts", async actor =>
        {
            if (!CanCount(actor)) throw Forbidden();
            return await FindLabel(actor, company, warehouse, input, ct);
        }, ct);

    private async Task<CountLabel> FindLabel(ModuleActor actor, Guid company, Guid warehouse, ScanPlace input,
        CancellationToken ct)
    {
        if (input.PlaceId == Guid.Empty) throw Invalid();
        var tenant = actor.TenantId;
        var site = await CountSite(actor, company, warehouse, true, ct);
        if (!await Rows<StorageBin>(tenant, company)
            .AnyAsync(p => p.WarehouseId == warehouse && p.Id == input.PlaceId, ct)) throw Missing();
        var match = await articles.Identify(tenant, input, ct);
        var account = await Rows<StockAccount>(tenant, company)
            .SingleOrDefaultAsync(a => a.Warehouse == site.Code && a.VariantId == match.VariantId, ct)
            ?? throw Missing();
        var balance = await Current(tenant, company, account.Id, ct);
        var rule = await Tracking(tenant, company, account.VariantId, ct);
        return new CountLabel(account.Id, match.Id, input.PlaceId, balance.Article, account.Unit,
            balance.Sequence, rule?.Revision ?? 0, rule?.Serial == true, rule?.Batch == true,
            rule?.Serial == true ? Label(match.Serial) : null, rule?.Batch == true ? Label(match.Batch) : null);
    }

    private async Task<decimal> Expected(Guid tenant, Guid company, Guid account, Guid place, string? serial,
        string? batch, CancellationToken ct)
    {
        var initial = await Rows<StorageBin>(tenant, company).Where(p => p.Id == place).Select(p => p.Initial).SingleAsync(ct);
        var entries = Rows<StockEntry>(tenant, company).Where(e => e.AccountId == account &&
            e.Kind != "consign" && e.Kind != "return" && e.Serial == serial);
        var quantity = await entries.Where(e => (e.PlaceId == place || initial && e.PlaceId == null) && e.Batch == batch)
            .SumAsync(e => e.Delta, ct);
        if (serial != null && quantity == 0 && await entries.SumAsync(e => e.Delta, ct) != 0) throw Conflict();
        return quantity;
    }

    public Task<CountFile> Enter(Guid tenant, Guid company, Guid warehouse, EnterCount input, CancellationToken ct) =>
        Scope(tenant, company, "count", async actor =>
        {
            if (input.Scan == null || input.RequestId == Guid.Empty || input.AccountId == Guid.Empty ||
                input.LabelId == Guid.Empty || input.Sequence < 0 || input.Tracking < 0) throw Invalid();
            var tag = await FindLabel(actor, company, warehouse, input.Scan, ct);
            if (tag.AccountId != input.AccountId || tag.LabelId != input.LabelId || tag.Tracking != input.Tracking)
                throw Conflict();
            var serial = Identifier(tag.NeedsSerial, tag.Serial, input.Serial);
            var batch = Identifier(tag.NeedsBatch, tag.Batch, input.Batch);
            var value = Counted(input.Quantity, serial);
            var reason = Text(input.Reason, 240);
            var prior = await CountRetry(actor, company, warehouse, input.RequestId, "count", reason, ct);
            if (prior != null)
            {
                if (prior.AccountId != tag.AccountId || prior.PlaceId != tag.PlaceId || prior.LabelId != tag.LabelId ||
                    prior.Sequence != input.Sequence || prior.Counted != value || prior.Tracking != tag.Tracking ||
                    prior.Serial != serial || prior.Batch != batch) throw Conflict();
                return await CountDetails(actor, company, warehouse, prior.CountId, null, ct);
            }
            if (tag.Sequence != input.Sequence || await LatestCounts(tenant, company, warehouse)
                .AnyAsync(s => s.AccountId == tag.AccountId && s.PlaceId == tag.PlaceId && s.Serial == serial && s.Batch == batch &&
                    s.Expected != s.Counted && (s.Action == "count" || s.Action == "recount"), ct)) throw Conflict();
            var expected = await Expected(tenant, company, tag.AccountId, tag.PlaceId, serial, batch, ct);
            var step = new CountStep(tenant, company, Guid.CreateVersion7(), 1, input.RequestId, warehouse,
                tag.AccountId, tag.PlaceId, tag.LabelId, tag.Sequence, tag.Tracking, serial, batch, expected, value,
                "count", reason, null, actor.UserId, Now);
            return await SaveCount(actor, step, ct);
        }, ct);
}
