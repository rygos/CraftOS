using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;
using static CraftOS.Inventory.WarehouseRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook
{
    private static StoragePermit PermitInfo(BinPermit p) => new(p.Revision, p.Allowed, p.Reason, p.ActorId, p.OccurredAt);

    private async Task CheckPlace(Guid tenant, Guid company, Guid warehouse, Guid place, ModuleActor actor,
        bool write, CancellationToken ct)
    {
        if (!await Visible(tenant, company, actor, write).AnyAsync(w => w.Id == warehouse, ct) ||
            !await Rows<StorageBin>(tenant, company).AnyAsync(b => b.Id == place && b.WarehouseId == warehouse, ct))
            throw Missing();
    }

    public Task<StoragePermit[]> Permits(Guid tenant, Guid company, Guid warehouse, Guid place, CancellationToken ct) =>
        Scope(tenant, company, "read", async actor =>
        {
            await CheckPlace(tenant, company, warehouse, place, actor, false, ct);
            var history = await Rows<BinPermit>(tenant, company).Where(p => p.PlaceId == place)
                .OrderByDescending(p => p.Revision).Take(25).ToArrayAsync(ct);
            return history.Select(PermitInfo).ToArray();
        }, ct);

    public Task<StoragePermit> Permit(Guid tenant, Guid company, Guid warehouse, Guid place, SetStoragePermit input,
        CancellationToken ct) =>
        Scope(tenant, company, "permit", async actor =>
        {
            await CheckPlace(tenant, company, warehouse, place, actor, true, ct);
            var previous = await Rows<BinPermit>(tenant, company).Where(p => p.PlaceId == place)
                .OrderByDescending(p => p.Revision).FirstOrDefaultAsync(ct);
            CheckRevision(input.Revision, previous?.Revision ?? 0);
            if (input.Allowed is not bool allowed || allowed == (previous?.Allowed ?? false)) throw Invalid();
            var decision = new BinPermit(tenant, company, place, input.Revision + 1, allowed,
                Text(input.Reason), actor.UserId, Now);
            db.Add(decision);
            await db.SaveChangesAsync(ct);
            return PermitInfo(decision);
        }, ct);

    private static HazardInfo Safety(MaterialSafety h) =>
        new(h.Revision, h.Number, h.Name, h.Reference, h.Information, h.Approved, h.Reason, h.ActorId, h.OccurredAt);

    private Task<MaterialSafety?> LatestSafety(Guid tenant, Guid company, Guid variant, CancellationToken ct) =>
        Rows<MaterialSafety>(tenant, company).Where(h => h.VariantId == variant)
            .OrderByDescending(h => h.Revision).FirstOrDefaultAsync(ct);

    private async Task<Guid> Material(Guid tenant, Guid company, Guid id, ModuleActor actor, bool write, CancellationToken ct)
    {
        var account = await Rows<StockAccount>(tenant, company).SingleOrDefaultAsync(a => a.Id == id, ct) ?? throw Missing();
        if (!await Visible(tenant, company, actor, write).AnyAsync(w => w.Code == account.Warehouse, ct)) throw Missing();
        return account.VariantId;
    }

    public Task<HazardInfo[]> Hazards(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scope(tenant, company, "read", async actor =>
        {
            var variant = await Material(tenant, company, id, actor, false, ct);
            var history = await Rows<MaterialSafety>(tenant, company).Where(h => h.VariantId == variant)
                .OrderByDescending(h => h.Revision).Take(25).ToArrayAsync(ct);
            return history.Select(Safety).ToArray();
        }, ct);

    public Task<HazardInfo> Describe(Guid tenant, Guid company, Guid id, DescribeHazard input, CancellationToken ct) =>
        Scope(tenant, company, "mark", async actor =>
        {
            var variant = await Material(tenant, company, id, actor, true, ct);
            var previous = await LatestSafety(tenant, company, variant, ct);
            CheckRevision(input.Revision, previous?.Revision ?? 0);
            var (reference, information) = SafetyDetails(input);
            var next = new MaterialSafety(tenant, company, variant, input.Revision + 1, Number(input.Number),
                Text(input.Name, 120), reference, information, false, Text(input.Reason), actor.UserId, Now);
            if (previous != null && previous.Name == next.Name && previous.Number == next.Number &&
                previous.Reference == reference && previous.Information == information) throw Invalid();
            db.Add(next);
            await db.SaveChangesAsync(ct);
            return Safety(next);
        }, ct);

    public Task<HazardInfo> Decide(Guid tenant, Guid company, Guid id, DecideSafety input, CancellationToken ct) =>
        Scope(tenant, company, "approve", async actor =>
        {
            var variant = await Material(tenant, company, id, actor, true, ct);
            var previous = await LatestSafety(tenant, company, variant, ct) ?? throw Missing();
            CheckRelease(Safety(previous), input);
            var next = previous with
            {
                Approved = input.Approve!.Value, Revision = input.Revision + 1,
                Reason = Text(input.Reason), ActorId = actor.UserId, OccurredAt = Now
            };
            db.Add(next);
            await db.SaveChangesAsync(ct);
            return Safety(next);
        }, ct);
}
