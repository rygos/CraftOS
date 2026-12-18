using CraftOS.Context;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.GoodsRules;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice : IGoodsReceipts
{
    private IQueryable<GoodsReceipt> CountedReceipts(Guid tenant, Guid company)
    {
        var rejected = Rows<GoodsDecision>(tenant, company).Where(v => v.Status == "rejected");
        return Rows<GoodsReceipt>(tenant, company).Where(r => !rejected.Any(v => v.ReceiptId == r.Id));
    }

    public Task<DeliveryPage> Due(Guid tenant, Guid company, bool late, bool complete, DateOnly? date, Guid? after,
        CancellationToken ct) =>
        Scope(tenant, company, "deliveries", async actor =>
        {
            if (late && complete || date.HasValue != after.HasValue || after == Guid.Empty) throw Invalid();
            var today = BusinessDay(Now);
            var steps = Rows<PurchaseStep>(tenant, company);
            var counted = CountedReceipts(tenant, company);
            var promises = Rows<DeliveryPromise>(tenant, company);
            var projects = actor.Can("projects.directory.read") && actor.Can("crm.customers.read");
            var query = from d in Rows<PurchaseDemand>(tenant, company)
                        join link in Rows<PurchaseOrigin>(tenant, company) on d.Id equals link.DemandId
                        join order in Rows<PurchaseOrder>(tenant, company) on link.OrderId equals order.Id
                        let status = steps.Where(s => s.OrderId == order.Id).OrderByDescending(s => s.Sequence)
                            .Select(s => s.Status).FirstOrDefault()
                        where (status == "sent" || status == "confirmed") && (projects || d.Warehouse != null)
                        let expected = promises.Where(p => p.DemandId == d.Id).OrderByDescending(p => p.Revision)
                            .Select(p => (DateOnly?)p.ExpectedOn).FirstOrDefault() ?? d.NeededBy
                        let remaining = d.Quantity - counted.Where(r => r.DemandId == d.Id).Sum(r => r.Quantity)
                        where (complete ? remaining == 0 : remaining > 0) && (!late || expected < today) &&
                            (date == null || expected > date || expected == date && d.Id.CompareTo(after!.Value) > 0)
                        orderby expected, d.Id
                        select new { link.OrderId, order.Number, d.Content, d.Id, Remaining = remaining, Expected = expected };
            var page = await query.Take(26).ToArrayAsync(ct);
            var orders = page.Take(25).Select(p => p.OrderId).Distinct().ToArray();
            var drafts = await steps.Where(s => orders.Contains(s.OrderId) && s.Status == "draft" &&
                !steps.Any(newer => newer.OrderId == s.OrderId && newer.Revision > s.Revision))
                .Select(s => s.Content).ToArrayAsync(ct);
            var positions = drafts.SelectMany(content => Decode<Change>(content).Version?.Lines ?? throw Unavailable())
                .ToDictionary(line => line.Demand.Id, line => line.Position);
            var items = page.Take(25).Select(row =>
            {
                var d = Decode<DemandLine>(row.Content);
                return new DeliveryDue(row.OrderId, d.Id, positions[d.Id], row.Number, d.Supplier,
                    d.Article.Name, d.Article.Variant?.Code,
                    d.Warehouse ?? d.Project!.Number, d.Project != null, d.Unit, d.Quantity,
                    Units(row.Remaining), d.NeededBy, row.Expected, !complete && row.Expected < today);
            }).ToArray();
            return new DeliveryPage(today, items, page.Length > 25 ? page[24].Expected : null,
                page.Length > 25 ? page[24].Id : null);
        }, ct);

    private sealed record Shipment(PurchaseFile Order, PurchaseLine Line, DeliveryPlace[] Places)
    {
        public DemandLine Demand => Line.Demand;
        public DateOnly Ordered => Order.Versions[0].OrderDate;

        public DeliveryPlace Target(Guid placeId)
        {
            var place = Places.SingleOrDefault(p => p.PlaceId == placeId) ?? throw Missing();
            if (!place.Writable) throw Forbidden();
            return place;
        }
    }

    private async Task<Shipment> ShipmentFor(ModuleActor actor, Guid company, Guid orderId, Guid demandId,
        CancellationToken ct)
    {
        var order = await Load(actor, company, orderId, ct);
        if (order.Events[0].Status is not ("sent" or "confirmed")) throw Conflict();
        var line = order.Versions[0].Lines.SingleOrDefault(l => l.Demand.Id == demandId) ?? throw Missing();
        var places = await receiving.Places(actor.TenantId, company, line.Demand, ct);
        return new(order, line, places);
    }

    public Task<DeliveryFile> Delivery(Guid tenant, Guid company, Guid orderId, Guid demandId, CancellationToken ct) =>
        Scope(tenant, company, "deliveries", async actor =>
            await Describe(actor, await ShipmentFor(actor, company, orderId, demandId, ct), ct), ct);

    private async Task<DeliveryFile> Describe(ModuleActor actor, Shipment shipment, CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var company = shipment.Order.CompanyId;
        var demand = shipment.Demand;
        var promises = await Rows<DeliveryPromise>(tenant, company).Where(p => p.DemandId == demand.Id)
            .OrderByDescending(p => p.Revision)
            .Select(p => new DeliveryDate(p.Revision, p.ExpectedOn, p.Reason, p.ActorId, p.OccurredAt)).ToArrayAsync(ct);
        var receipts = await Rows<GoodsReceipt>(tenant, company).Where(r => r.DemandId == demand.Id)
            .OrderByDescending(r => r.Id).ToArrayAsync(ct);
        var ids = receipts.Select(r => r.Id).ToArray();
        var decisions = await Rows<GoodsDecision>(tenant, company).Where(v => ids.Contains(v.ReceiptId))
            .OrderByDescending(v => v.Revision).ToArrayAsync(ct);
        var history = decisions.ToLookup(v => v.ReceiptId,
            v => new GoodsVerdict(v.Revision, v.Status, v.Reason, v.ActorId, v.OccurredAt));
        var allowed = shipment.Places.Select(p => p.PlaceId).ToHashSet();
        var visible = receipts.Where(r => allowed.Contains(r.PlaceId)).ToArray();
        var posted = await receiving.Posted(tenant, company, visible.Select(r => r.PostingId).ToArray(), ct);
        string Status(Guid id) => history[id].FirstOrDefault()?.Status ?? "review";
        var lots = visible.Select(r => new ReceivedLot(r.Id, r.PlaceId, r.Slip, r.SlipLine, r.ArrivedOn,
            Units(r.Quantity), r.Note, Status(r.Id), history[r.Id].ToArray(), posted.GetValueOrDefault(r.PostingId),
            r.ActorId, r.OccurredAt)).ToArray();
        decimal Total(string status) => receipts.Where(r => Status(r.Id) == status).Sum(r => r.Quantity);
        var received = receipts.Sum(r => r.Quantity);
        var rejected = Total("rejected");
        var receive = actor.Can("purchasing.receipts.receive");
        var rights = new DeliveryRights(receive, actor.Can("purchasing.receipts.inspect"),
            receive && actor.Can("inventory.stock.post"), actor.Can("purchasing.claims.read"));
        return new(shipment.Order.Id, shipment.Order.Number, shipment.Ordered, BusinessDay(Now), shipment.Line.Position,
            demand, rights, promises, promises.FirstOrDefault()?.ExpectedOn ?? demand.NeededBy,
            Units(Amount(demand.Quantity) - received + rejected), Units(received), Units(Total("review")),
            Units(Total("blocked")), Units(Total("accepted")), Units(rejected), shipment.Places, lots,
            visible.Length != receipts.Length);
    }
}
