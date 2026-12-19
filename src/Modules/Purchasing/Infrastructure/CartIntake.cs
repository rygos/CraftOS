using System.Text.Json;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice : ICartIntake
{
    public Task<PurchaseParty> Partner(Guid tenant, Guid company, Guid supplier, CancellationToken ct) =>
        Scope(tenant, company, "prepare", _ => SupplierAt(tenant, supplier, false, ct), ct);

    public async Task<CartReview> Review(Guid tenant, Guid company, PurchaseParty supplier, CartQuote[] quote,
        CancellationToken ct)
    {
        if (quote.Length is < 1 or > 100 || quote.DistinctBy(q => q.RequestId).Count() != quote.Length)
            throw Invalid();
        if (supplier != await Partner(tenant, company, supplier.Id, ct)) throw Conflict();
        var rows = new CartMatch[quote.Length];
        for (var i = 0; i < quote.Length; i++)
        {
            if (quote[i].Position != i + 1) throw Invalid();
            rows[i] = await articles.Match(tenant, supplier.Number, quote[i], ct);
        }
        return new(supplier, rows, CartRules.Total(rows));
    }

    public async Task<Guid[]> Adopt(Guid tenant, Guid company, CartIntake intake, CancellationToken ct)
    {
        var supplier = intake.Review.Supplier;
        var warehouse = Number(intake.Warehouse);
        var deadline = Date(intake.NeededBy);
        var quotes = intake.Review.Items.Select(row => row.Quote).ToArray();
        var current = await Review(tenant, company, supplier, quotes, ct);
        if (intake.CartId == Guid.Empty || current.Total == null || current.Total != intake.Review.Total ||
            !current.Items.SequenceEqual(intake.Review.Items)) throw Conflict();
        return await Scope(tenant, company, "demand", async actor =>
        {
            if (supplier != await SupplierAt(tenant, supplier.Id, true, ct)) throw Conflict();
            var keys = quotes.Select(q => q.RequestId).ToArray();
            var saved = await Rows<PurchaseDemand>(tenant, company)
                .Where(d => keys.Contains(d.RequestId)).ToDictionaryAsync(d => d.RequestId, ct);
            if (saved.Count != 0 && saved.Count != keys.Length) throw Conflict();
            var ids = new List<Guid>();
            foreach (var item in current.Items)
            {
                var q = item.Quote;
                var origin = new ShopOrigin(intake.CartId, q.Position, intake.Issued, q.NetPrice!, q.PriceBasis,
                    q.Notice, intake.Protocol, intake.Reference);
                var existing = saved.TryGetValue(q.RequestId, out var stored) ? Decode<DemandLine>(stored.Content) : null;
                var line = new DemandLine(existing?.Id ?? Guid.CreateVersion7(), q.RequestId, supplier.Id, supplier.Number,
                    supplier.Name, item.Article!, q.Quantity, q.Unit, item.UnitNet!, deadline, warehouse, null, null, null,
                    actor.UserId, existing?.RecordedAt ?? Now, ShopSource: origin);
                if (existing == null)
                    db.Add(new PurchaseDemand(tenant, company, line.Id, line.RequestId, supplier.Id, null,
                        JsonSerializer.Serialize(line), actor.UserId, line.RecordedAt));
                else if (line != existing) throw Conflict();
                ids.Add(line.Id);
            }
            await db.SaveChangesAsync(ct);
            return ids.ToArray();
        }, ct);
    }
}
