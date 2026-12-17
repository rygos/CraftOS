using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Catalog.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

public sealed partial class CatalogService
{
    public Task<ListReceipt> Import(Guid tenantId, ApplyList input, CancellationToken ct) =>
        Pricing(tenantId, "feed", true, async actor =>
        {
            if (input.RequestId == Guid.Empty || input.Lines is not { Length: > 0 and <= PricingRules.MaxLines } ||
                input.Lines.Any(line => line is null)) throw Invalid();
            var supplier = CatalogRules.Number(input.Supplier);
            var reference = CatalogRules.Text(input.Reference, 160);
            var digest = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
            var prior = await db.Set<PriceImport>().SingleOrDefaultAsync(b => b.TenantId == tenantId &&
                b.Id == input.RequestId, ct);
            if (prior != null)
            {
                if (prior.Digest != digest) throw Conflict();
                return await Receipt(tenantId, prior, ct);
            }

            var batch = new PriceImport(tenantId, input.RequestId, supplier, digest, actor.UserId, DateTime.UtcNow);
            db.Add(batch);
            var seen = new HashSet<Guid>();
            foreach (var line in input.Lines)
            {
                var number = CatalogRules.Number(line.Number);
                var code = CatalogRules.Number(line.VariantCode);
                var variant = await (from v in Variants(tenantId)
                                     join s in db.Set<SupplierNumber>() on v.ProductId equals s.ProductId
                                     where s.TenantId == tenantId && s.Supplier == supplier &&
                                           s.Number == number && v.Code == code
                                     select v).SingleOrDefaultAsync(ct) ?? throw Missing();
                if (variant.Retired || !seen.Add(variant.Id)) throw Conflict();
                await Prepare(actor, variant.Id, "purchase", supplier, line.Terms, reference, null, batch.Id, ct);
            }
            await db.SaveChangesAsync(ct);
            return await Receipt(tenantId, batch, ct);
        }, ct);

    private async Task<ListReceipt> Receipt(Guid tenantId, PriceImport batch, CancellationToken ct)
    {
        var ids = await db.Set<PriceEdition>().Where(p => p.TenantId == tenantId && p.ImportId == batch.Id)
            .OrderBy(p => p.Id).Select(p => p.Id).ToArrayAsync(ct);
        return new ListReceipt(batch.Id, batch.Supplier, ids);
    }
}
