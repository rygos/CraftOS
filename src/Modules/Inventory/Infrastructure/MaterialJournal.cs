using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.MovementRules;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook
{
    public Task<JournalPage> Journal(Guid tenant, Guid company, Guid id, string? serial, string? batch,
        string? order, Guid? before, CancellationToken ct) =>
        Scope(tenant, company, "read", async actor =>
        {
            var rights = Permissions(actor);
            if (order != null && !rights.Orders) throw Forbidden();
            var stock = await Current(tenant, company, id, ct);
            var variant = stock.Article.VariantId;
            var tracking = await Tracking(tenant, company, variant, ct);
            var accounts = await Rows<StockAccount>(tenant, company).Where(a => a.VariantId == variant)
                .ToDictionaryAsync(a => a.Id, ct);
            var codes = accounts.Values.Select(a => a.Warehouse).ToArray();
            var sites = await Visible(tenant, company, actor).Where(w => codes.Contains(w.Code))
                .ToDictionaryAsync(w => w.Code, ct);
            var places = await SitePlaces(tenant, company, sites.Values.Select(w => w.Id).ToArray(), ct);
            var writable = await Visible(tenant, company, actor, true).Where(w => codes.Contains(w.Code))
                .Select(w => w.Code).ToArrayAsync(ct);
            var ids = accounts.Keys.ToArray();
            var entries = Rows<StockEntry>(tenant, company).Where(e => ids.Contains(e.AccountId));
            var sequences = await entries.GroupBy(e => e.AccountId)
                .Select(g => new { Id = g.Key, Sequence = g.Max(e => e.Sequence) })
                .ToDictionaryAsync(e => e.Id, e => e.Sequence, ct);
            var destinations = accounts.Values.Where(a => a.Unit == stock.Unit && writable.Contains(a.Warehouse))
                .OrderBy(a => a.Warehouse).Select(a => new Destination(a.Id, a.Warehouse, sites[a.Warehouse].Name,
                    sequences.GetValueOrDefault(a.Id), places[sites[a.Warehouse].Id])).ToArray();
            var links = Rows<MaterialOrder>(tenant, company);
            var query = entries;
            if (Label(serial) is string s) query = query.Where(e => e.Serial == s);
            if (Label(batch) is string b) query = query.Where(e => e.Batch == b);
            if (order != null)
            {
                var number = Text(order, 80).ToUpperInvariant();
                query = query.Where(e => links.Any(o => o.RequestId == e.RequestId &&
                    o.AccountId == e.AccountId && o.Number == number));
            }
            if (before is Guid cursor)
            {
                var edge = await query.SingleOrDefaultAsync(e => e.RequestId == cursor, ct) ?? throw Missing();
                query = query.Where(e => e.OccurredAt < edge.OccurredAt ||
                    e.OccurredAt == edge.OccurredAt && (e.Sequence < edge.Sequence ||
                    e.Sequence == edge.Sequence && e.RequestId.CompareTo(cursor) < 0));
            }
            var page = await query.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Sequence)
                .ThenByDescending(e => e.RequestId)
                .Take(26).ToArrayAsync(ct);
            var requests = page.Select(e => e.RequestId).ToArray();
            var orders = rights.Orders
                ? await links.Where(o => requests.Contains(o.RequestId)).ToDictionaryAsync(o => o.RequestId, ct)
                : new Dictionary<Guid, MaterialOrder>();
            var orderRows = page.Where(e => e.Kind == "out" && e.Action == null && orders.ContainsKey(e.RequestId))
                .Select(e => e.Sequence).ToArray();
            var returns = await Rows<MaterialReturn>(tenant, company)
                .Where(r => ids.Contains(r.AccountId) && orderRows.Contains(r.Sequence))
                .GroupBy(r => new { r.AccountId, r.Sequence })
                .Select(g => new { g.Key.AccountId, g.Key.Sequence, Amount = g.Sum(e => e.Quantity) }).ToArrayAsync(ct);
            var reversed = await entries.Where(e => e.Action == "reverse-out" && e.RelatedSequence != null &&
                    orderRows.Contains(e.RelatedSequence.Value))
                .Select(e => new { e.AccountId, e.RelatedSequence }).ToArrayAsync(ct);
            var items = page.Take(25).Select(entry =>
            {
                var account = accounts[entry.AccountId];
                var address = sites.TryGetValue(account.Warehouse, out var site) ? places[site.Id] : [];
                var movement = DescribeMovement(entry, address, Rights(actor).Suppliers);
                var other = entry.RelatedAccount is Guid key && accounts.TryGetValue(key, out var target)
                    ? new JournalSite(key, target.Warehouse, entry.RelatedSequence!.Value) : null;
                var assignment = orders.TryGetValue(entry.RequestId, out var linked) && linked.AccountId == entry.AccountId
                    ? OrderInfo(linked) : null;
                var returned = returns.FirstOrDefault(r => r.AccountId == entry.AccountId && r.Sequence == entry.Sequence);
                var remaining = assignment != null && entry.Kind == "out" && entry.Action == null &&
                    !reversed.Any(e => e.AccountId == entry.AccountId && e.RelatedSequence == entry.Sequence)
                    ? Format(-entry.Delta - (returned?.Amount ?? 0m)) : null;
                var canCorrect = rights.Correct && entry.Digest is not (GoodsOrigin or CountOrigin or ReturnOrigin) && writable.Contains(account.Warehouse) &&
                    entry.Sequence == sequences[account.Id] && entry.Action == null &&
                    (entry.Kind == "in" || entry.Kind == "out" && rights.Orders && returned == null);
                var origins = entry.Layers == null ? [] : Decode(entry).Where(p => accounts.ContainsKey(p.AccountId))
                    .Select(p => new MovementOrigin(accounts[p.AccountId].Warehouse, p.Sequence, Format(p.Quantity))).ToArray();
                return new JournalLine(account.Id, account.Warehouse, account.Unit, movement, other,
                    assignment, remaining, canCorrect, origins);
            }).ToArray();
            var labels = sites.TryGetValue(stock.Warehouse, out var current)
                ? await Labels(tenant, company, id, places[current.Id].Single(p => p.Initial).Id,
                    Rights(actor).Suppliers, ct) : [];
            return new JournalPage(tracking, Manager(actor) && sites.ContainsKey(stock.Warehouse) &&
                sequences.Count == 0, rights, destinations, labels, items, page.Length > 25 ? page[24].RequestId : null);
        }, ct);
}
