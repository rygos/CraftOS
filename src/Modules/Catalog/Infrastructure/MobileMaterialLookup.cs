using CraftOS.Catalog.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

// Internal immutable observation only. No route, contract registration,
// warehouse authority, stock state or business-write permission.
internal sealed record ExactMobileMaterialLabel(Guid TenantId, Guid ProductId,
    Guid VariantId, long CatalogRevision, MarkView Label);

internal sealed record MobileMaterialVariantEvidence(Guid TenantId, Guid ProductId,
    Guid VariantId, long CatalogRevision, bool Retired);

internal static class MobileMaterialLookupRules
{
    internal static string ExactCode(Scan? input) => input switch
    {
        { Kind: "barcode" } barcode => CatalogRules.Payload(barcode.Code, 96),
        { Kind: "qr" } qr => CatalogRules.Payload(qr.Code, 200),
        _ => throw Invalid()
    };

    internal static MarkView SingleLabel(Scan input, IReadOnlyList<MarkView> matches)
    {
        // Count before looking at any variant or warehouse eligibility.
        if (matches.Count != 1) throw Unavailable();
        var label = matches[0];
        if (label is null || label.Id == Guid.Empty || label.VariantId == Guid.Empty ||
            !string.Equals(input.Kind == "barcode" ? label.Barcode : label.Qr,
                ExactCode(input), StringComparison.Ordinal)) throw Unavailable();
        return label;
    }

    internal static ExactMobileMaterialLabel ActiveVariant(Guid tenant, MarkView label,
        IReadOnlyList<MobileMaterialVariantEvidence> matches)
    {
        if (matches.Count != 1) throw Unavailable();
        var variant = matches[0];
        if (tenant == Guid.Empty || label.Id == Guid.Empty || variant is null || variant.TenantId != tenant ||
            variant.ProductId == Guid.Empty || variant.VariantId == Guid.Empty ||
            variant.VariantId != label.VariantId || variant.Retired ||
            variant.CatalogRevision <= 0) throw Unavailable();
        return new(tenant, variant.ProductId, variant.VariantId, variant.CatalogRevision, label);
    }
}

public sealed partial class CatalogService
{
    // One existing tenant-scoped catalog.read transaction. Retain the exact
    // label cardinality and product/variant state from that same snapshot;
    // never fall back to another variant or normalize a scan into a match.
    internal Task<ExactMobileMaterialLabel> ReadExactMobileMaterialLabel(Guid tenant,
        Scan input, CancellationToken ct) =>
        Query(tenant, async _ =>
        {
            var code = MobileMaterialLookupRules.ExactCode(input);
            var labels = db.Set<TrackingLabel>().AsNoTracking().Where(l => l.TenantId == tenant);
            var candidates = input.Kind == "barcode"
                ? labels.Where(l => l.Barcode == code)
                : labels.Where(l => l.Qr == code);
            var matches = await candidates.Take(2)
                .Select(l => new MarkView(l.Id, l.VariantId, l.Barcode, l.Qr, l.Batch, l.Serial))
                .ToArrayAsync(ct);
            var label = MobileMaterialLookupRules.SingleLabel(input, matches);
            var variants = await (from v in Variants(tenant).AsNoTracking()
                                  join p in Products(tenant).AsNoTracking()
                                      on new { v.TenantId, Id = v.ProductId } equals new { p.TenantId, p.Id }
                                  where v.Id == label.VariantId
                                  select new MobileMaterialVariantEvidence(v.TenantId, p.Id, v.Id,
                                      p.Revision, v.Retired))
                .Take(2).ToArrayAsync(ct);
            ct.ThrowIfCancellationRequested();
            return MobileMaterialLookupRules.ActiveVariant(tenant, label, variants);
        }, ct);
}
