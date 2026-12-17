using CraftOS.Catalog.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Catalog.CatalogRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

public sealed partial class CatalogService
{
    private IQueryable<Variant> Variants(Guid tenantId) => db.Set<Variant>().Where(v => v.TenantId == tenantId);

    private async Task<ProductLink> Link(Guid tenantId, Guid variantId, CancellationToken ct) =>
        await (from v in Variants(tenantId)
               join p in Products(tenantId) on v.ProductId equals p.Id
               where v.Id == variantId
               select new ProductLink(v.Id, p.Number, v.Code, v.Name, v.Retired)).SingleOrDefaultAsync(ct)
            ?? throw Missing();

    public Task<ProductView> AddVariant(Guid tenantId, Guid id, NewVariant input, CancellationToken ct) =>
        Edit(tenantId, async actor =>
        {
            var product = await Current(tenantId, id, input.Revision, ct);
            if (await Variants(tenantId).CountAsync(v => v.ProductId == id, ct) >= 128) throw Conflict();
            db.Add(new Variant(tenantId, Guid.CreateVersion7(), id, Number(input.Code), Text(input.Name, 160), false));
            return await Save(actor, product, "variant.add", ct);
        }, ct);

    public Task<ProductView> Retire(Guid tenantId, Guid id, Guid variantId, long revision, CancellationToken ct) =>
        Edit(tenantId, async actor =>
        {
            var product = await Current(tenantId, id, revision, ct);
            var variant = await Variants(tenantId).SingleOrDefaultAsync(v => v.Id == variantId && v.ProductId == id, ct)
                ?? throw Missing();
            if (variant.Retired) throw Conflict();
            db.Entry(variant).Property(v => v.Retired).CurrentValue = true;
            return await Save(actor, product, "variant.retire", ct);
        }, ct);

    private IQueryable<Substitute> Links(Guid tenantId, Guid sourceId) =>
        db.Set<Substitute>().Where(s => s.TenantId == tenantId && s.VariantId == sourceId);

    public Task<ProductView> Approve(Guid tenantId, Guid id, Guid variantId, ApproveLink input, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "catalog.approve", CanApprove, async actor =>
        {
            ValidateLink(variantId, input.TargetId, input.Kind);
            var product = await Current(tenantId, id, input.Revision, ct);
            if (!await Variants(tenantId).AnyAsync(v => v.Id == variantId && v.ProductId == id, ct)) throw Missing();
            if ((await Link(tenantId, input.TargetId, ct)).Retired ||
                await Links(tenantId, variantId).CountAsync(ct) >= 32) throw Conflict();

            // Serializability protects against two concurrent edges closing a cycle on different products.
            var cycle = await db.Database.SqlQuery<bool>($"""
                WITH RECURSIVE linked(id) AS (
                    SELECT target_id FROM catalog.substitute WHERE tenant_id = {tenantId} AND variant_id = {input.TargetId}
                    UNION
                    SELECT s.target_id FROM catalog.substitute s JOIN linked l ON s.variant_id = l.id
                    WHERE s.tenant_id = {tenantId}
                )
                SELECT EXISTS (SELECT 1 FROM linked WHERE id = {variantId}) AS "Value"
                """).ToArrayAsync(ct);
            if (cycle.Single()) throw Conflict();
            db.Add(new Substitute(tenantId, variantId, input.TargetId, input.Kind!, actor.UserId, DateTime.UtcNow));
            return await Save(actor, product, "substitute.approve", ct);
        }, ct, System.Data.IsolationLevel.Serializable);

    private async Task<ProductLink> Replacement(Guid tenantId, Guid variantId, CancellationToken ct)
    {
        var seen = new HashSet<Guid> { variantId };
        while (true)
        {
            var next = await Links(tenantId, variantId).Where(s => s.Kind == "replacement")
                .Select(s => (Guid?)s.TargetId).SingleOrDefaultAsync(ct) ?? throw Missing();
            if (!seen.Add(next)) throw Conflict();
            var target = await Link(tenantId, next, ct);
            if (!target.Retired) return target;
            variantId = next;
        }
    }

    public Task<ProductLink> Resolve(Guid tenantId, Guid variantId, bool replacement, CancellationToken ct) =>
        Query(tenantId, async _ => replacement
            ? await Replacement(tenantId, variantId, ct)
            : await Link(tenantId, variantId, ct), ct);

    public Task<MarkView> Mark(Guid tenantId, Guid variantId, NewLabel input, CancellationToken ct) =>
        Edit(tenantId, async actor =>
        {
            if ((await Link(tenantId, variantId, ct)).Retired) throw Conflict();
            var label = new TrackingLabel(tenantId, Guid.CreateVersion7(), variantId,
                Payload(input.Barcode, 96), Payload(input.Qr, 200), Lot(input.Batch), Lot(input.Serial), actor.UserId, DateTime.UtcNow);
            db.Add(label);
            await Record(actor, label.Id, 1, "label.add", ct);
            return new MarkView(label.Id, variantId, label.Barcode, label.Qr, label.Batch, label.Serial);
        }, ct);

    public Task<CatalogPage<MarkView>> Labels(Guid tenantId, Guid variantId, Guid? after, CancellationToken ct) =>
        Query(tenantId, async _ =>
        {
            await Link(tenantId, variantId, ct);
            var query = db.Set<TrackingLabel>().Where(l => l.TenantId == tenantId && l.VariantId == variantId);
            if (after is Guid cursor) query = query.Where(l => l.Id.CompareTo(cursor) > 0);
            var rows = await query.OrderBy(l => l.Id).Take(26)
                .Select(l => new MarkView(l.Id, l.VariantId, l.Barcode, l.Qr, l.Batch, l.Serial)).ToArrayAsync(ct);
            return new CatalogPage<MarkView>(rows.Take(25).ToArray(), rows.Length > 25 ? rows[24].Id : null);
        }, ct);

    public Task<Identification> Identify(Guid tenantId, Scan input, Guid? requiredVariant, CancellationToken ct) =>
        Query(tenantId, async _ =>
        {
            var payload = Payload(input.Code, input.Kind == "barcode" ? 96 : 200);
            var labels = db.Set<TrackingLabel>().Where(l => l.TenantId == tenantId);
            var query = input.Kind switch
            {
                "barcode" => labels.Where(l => l.Barcode == payload),
                "qr" => labels.Where(l => l.Qr == payload),
                _ => throw Invalid()
            };
            var label = await query.Select(l => new MarkView(l.Id, l.VariantId, l.Barcode, l.Qr, l.Batch, l.Serial))
                .SingleOrDefaultAsync(ct) ?? throw Missing();
            var variant = await Link(tenantId, label.VariantId, ct);
            if (requiredVariant is Guid required)
            {
                if (variant.Retired) throw Conflict();
                if (required != variant.Id && !await Links(tenantId, required).AnyAsync(s => s.TargetId == variant.Id, ct))
                {
                    if (!await Links(tenantId, required).AnyAsync(s => s.Kind == "replacement", ct) ||
                        (await Replacement(tenantId, required, ct)).Id != variant.Id) throw Conflict();
                }
            }
            return new Identification(variant, label);
        }, ct);
}
