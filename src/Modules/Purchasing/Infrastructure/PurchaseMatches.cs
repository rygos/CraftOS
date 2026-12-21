using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.GoodsRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice : IPurchaseMatches
{
    public Task<bool> Accessible(Guid tenant, Guid company, CancellationToken ct) =>
        gate.WithActor(tenant, actor => Task.FromResult(Allowed(actor, company, "compare")), ct);

    public Task<Guid[]> Matched(Guid tenant, Guid company, Guid[] ids, CancellationToken ct) =>
        Scope(tenant, company, "compare", _ => Rows<MatchedInvoice>(tenant, company)
            .Where(item => ids.Contains(item.IncomingId)).Select(item => item.IncomingId).ToArrayAsync(ct), ct);

    public Task<InvoiceComparison> Compare(Guid tenant, Guid company, PurchaseBill bill, CancellationToken ct) =>
        Scope(tenant, company, "compare", actor => CompareUnderLock(actor, company, bill, ct), ct);

    public Task<InvoiceComparison> Record(Guid tenant, Guid company, PurchaseBill bill, InvoiceComparison review,
        CancellationToken ct) =>
        Scope(tenant, company, "match", async actor =>
        {
            var current = await CompareUnderLock(actor, company, bill, ct);
            if (current.OrderId is not Guid order || current.OrderId != review.OrderId ||
                current.Revision != review.Revision || current.ReceiptKey != review.ReceiptKey || current.Problem != null ||
                current.Lines.Any(line => line.Problem != null)) throw Conflict();

            var lines = new List<LineComparison>();
            foreach (var line in current.Lines)
            {
                var selected = review.Lines.SingleOrDefault(r => r.Position == line.Position) ?? throw Conflict();
                if (line.Account == null)
                {
                    lines.Add(line);
                    continue;
                }
                var target = selected.Account?.Target ?? throw Conflict();
                if (selected.Account.Project != line.Account.Project || selected.Account.Plan != line.Account.Plan ||
                    line.Account.Target != null && target != line.Account.Target) throw Conflict();
                lines.Add(line with { Account = line.Account with { Target = target } });
            }
            if (current.MatchedAt != null) return current;
            var result = current with { MatchedAt = Now, MatchedBy = actor.UserId, CanConfirm = false, Lines = lines.ToArray() };
            db.Add(new MatchedInvoice(tenant, company, order, bill.IncomingId, JsonSerializer.Serialize(result),
                actor.UserId, result.MatchedAt.Value));
            await db.SaveChangesAsync(ct);
            return result;
        }, ct);

    private async Task<InvoiceComparison> CompareUnderLock(ModuleActor actor, Guid company, PurchaseBill bill,
        CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var save = Allowed(actor, company, "match");
        InvoiceComparison Issue(string problem) => new(bill.IncomingId, bill.Digest, bill.Number, bill.Seller,
            bill.OrderReference, bill.Net, null, null, problem, []);
        if (!bill.Final) return Issue("document");
        var id = await Rows<PurchaseOrder>(tenant, company).Where(o => o.Number == bill.OrderReference)
            .Select(o => (Guid?)o.Id).SingleOrDefaultAsync(ct);
        if (!id.HasValue) return Issue("order");
        var file = await Load(actor, company, id.Value, ct);
        var version = file.Versions[0];
        await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.match_order', {file.Id.ToString()}, true)", ct);
        var supplier = await db.Set<SupplierRevision>().AsNoTracking()
            .SingleOrDefaultAsync(s => s.TenantId == tenant && s.SupplierId == version.Supplier.Id &&
                s.Revision == version.Supplier.Revision, ct) ?? throw Unavailable();
        var details = Decode<SupplierVersion>(supplier.Content).Details;
        if (!string.Equals(details.Name, bill.Seller, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(details.Street, bill.Address.Street, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(details.PostalCode, bill.Address.PostalCode, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(details.City, bill.Address.City, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(details.Country, bill.Address.Country, StringComparison.OrdinalIgnoreCase)) return Issue("supplier");
        if (file.Events[0].Status is not ("sent" or "confirmed") || version.OrderDate > bill.IssuedOn)
            return Issue("state");

        var history = await Rows<MatchedInvoice>(tenant, company).Where(r => r.OrderId == file.Id)
            .Select(r => r.Content).ToArrayAsync(ct);
        var previous = history.Select(Decode<InvoiceComparison>).ToArray();
        var existing = previous.SingleOrDefault(r => r.IncomingId == bill.IncomingId);
        if (existing != null)
        {
            if (existing.Digest != bill.Digest) throw Conflict();
            foreach (var line in existing.Lines)
            {
                var demand = version.Lines.Single(l => l.Position == line.Position).Demand;
                var places = await receiving.Places(tenant, company, demand, ct);
                var receipts = await Rows<GoodsReceipt>(tenant, company).Where(r => r.DemandId == demand.Id)
                    .Select(r => new { r.Id, r.PlaceId }).ToDictionaryAsync(r => r.Id, r => r.PlaceId, ct);
                if (line.Deliveries!.Any(l => !places.Any(p => p.PlaceId == receipts[l.ReceiptId]))) throw Forbidden();
            }
            return existing with { CanConfirm = save };
        }

        var rows = new List<LineComparison>();
        var candidates = bill.Items.Select(item => version.Lines.Where(l => MatchingRules.RefersTo(item, l)).ToArray()).ToArray();
        for (var index = 0; index < bill.Items.Length; index++)
        {
            var item = bill.Items[index];
            var options = candidates[index];
            if (options.Length != 1 || candidates.Count(c => c.Length == 1 && c[0].Position == options[0].Position) != 1)
            {
                rows.Add(new(item, options.Length == 0 ? "article" : "ambiguous"));
                continue;
            }
            var line = options[0];
            var earlier = previous.SelectMany(match => match.Lines).Where(l => l.Position == line.Position).ToArray();
            var parts = await RemainingLots(tenant, company, line.Demand, earlier, ct);
            rows.Add(MatchingRules.Compare(item, line, version.Agreement, parts, earlier));
        }
        var allocation = rows.Select(row => new { row.Position, row.Deliveries });
        var key = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(allocation)));
        return new(bill.IncomingId, bill.Digest, bill.Number, bill.Seller, file.Number, bill.Net, file.Id,
            version.Revision, null, rows.ToArray(), CanConfirm: save, ReceiptKey: key);
    }

    private async Task<ReceiptPart[]> RemainingLots(Guid tenant, Guid company, DemandLine demand,
        LineComparison[] earlier, CancellationToken ct)
    {
        var accepted = Rows<GoodsDecision>(tenant, company).Where(v => v.Status == "accepted");
        var receipts = await Rows<GoodsReceipt>(tenant, company)
            .Where(r => r.DemandId == demand.Id && accepted.Any(v => v.ReceiptId == r.Id))
            .OrderBy(r => r.ArrivedOn).ThenBy(r => r.Id).ToArrayAsync(ct);
        if (receipts.Length == 0) return [];
        var places = await receiving.Places(tenant, company, demand, ct);
        if (receipts.Any(r => !places.Any(p => p.PlaceId == r.PlaceId))) throw Forbidden();
        var stock = await receiving.Posted(tenant, company, receipts.Select(r => r.PostingId).ToArray(), ct);
        var ids = receipts.Select(r => r.Id).ToArray();
        var cancelled = Rows<ClaimStep>(tenant, company).Where(step => step.Action == "cancel");
        var claims = await Rows<SupplierClaim>(tenant, company)
            .Where(c => ids.Contains(c.ReceiptId) && !cancelled.Any(s => s.ClaimId == c.Id))
            .Select(c => new { c.ReceiptId, c.Quantity }).ToArrayAsync(ct);
        var used = earlier.SelectMany(l => l.Deliveries!).ToLookup(r => r.ReceiptId, r => Amount(r.Quantity));
        var held = claims.ToLookup(c => c.ReceiptId, c => c.Quantity);
        var parts = new List<ReceiptPart>();
        foreach (var receipt in receipts)
        {
            if (receipt.AccountId.HasValue && !stock.ContainsKey(receipt.PostingId)) continue;
            var open = receipt.Quantity - held[receipt.Id].Sum() - used[receipt.Id].Sum();
            if (open > 0) parts.Add(new(receipt.Id, receipt.Slip, receipt.SlipLine, Units(open)));
        }
        return parts.ToArray();
    }
}
