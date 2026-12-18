using CraftOS.Inventory.Contracts.V1;
using CraftOS.Purchasing.Contracts.V1;

namespace CraftOS.Purchasing;

public sealed class Receiving(IInboundStock stock)
{
    private static InboundLine Line(DemandLine demand) => new(demand.Article.ProductId, demand.Article.Variant?.Id,
        demand.Unit, demand.Warehouse, demand.Project?.Number, demand.StockSource?.Id);

    public async Task<DeliveryPlace[]> Places(Guid tenant, Guid company, DemandLine demand, CancellationToken ct)
    {
        var options = await stock.Destinations(tenant, company, Line(demand), ct);
        return options.Select(p => new DeliveryPlace(p.PlaceId, p.AccountId, p.Warehouse, p.Name,
            p.Kind, p.Location, p.Bin, p.BinName, p.Writable, p.Serial, p.Batch)).ToArray();
    }

    public async Task<Dictionary<Guid, GoodsPosting>> Posted(Guid tenant, Guid company, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var postings = await stock.Posted(tenant, company, ids, ct);
        return postings.ToDictionary(p => p.PostingId,
            p => new GoodsPosting(p.Sequence, p.Serial, p.Batch, p.Actor, p.RecordedAt));
    }

    public async Task<Dictionary<Guid, ReturnProof>> Returned(Guid tenant, Guid company, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var results = await stock.Returned(tenant, company, ids, ct);
        return results.ToDictionary(p => p.PostingId,
            p => new ReturnProof(p.Reference, p.Sequence, p.Actor, p.RecordedAt));
    }

    public Task SendBack(Guid tenant, Guid company, DemandLine demand, Guid accountId, Guid placeId,
        Guid sourceId, Guid postingId, decimal quantity, string reference, Func<Task> checkClaim, CancellationToken ct) =>
        stock.SendBack(tenant, company, new InboundReturn(Line(demand), accountId, placeId, sourceId, postingId,
            quantity, reference), checkClaim, ct);

    public Task Book(Guid tenant, Guid company, DemandLine demand, Guid accountId, Guid placeId, Guid postingId,
        decimal quantity, string reference, AcceptStock input, CancellationToken ct) =>
        stock.Book(tenant, company, new InboundItem(Line(demand), accountId, placeId, postingId, quantity,
            reference, input.Serial, input.Batch), ct);
}
