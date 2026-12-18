namespace CraftOS.Inventory.Contracts.V1;

public sealed record InboundLine(Guid ProductId, Guid? VariantId, string Unit, string? Warehouse,
    string? Project, Guid? AccountId);
public sealed record InboundPlace(Guid PlaceId, Guid? AccountId, string Warehouse, string Name, string Kind,
    string Location, string Bin, string BinName, bool Writable, bool Serial, bool Batch);
public sealed record InboundPosting(Guid PostingId, long Sequence, string? Serial, string? Batch,
    Guid Actor, DateTime RecordedAt);
public sealed record InboundItem(InboundLine Line, Guid AccountId, Guid PlaceId, Guid PostingId, decimal Quantity,
    string Reference, string? Serial, string? Batch);

public interface IInboundStock
{
    Task<InboundPlace[]> Destinations(Guid tenant, Guid company, InboundLine line, CancellationToken ct);
    Task<InboundPosting[]> Posted(Guid tenant, Guid company, Guid[] postingIds, CancellationToken ct);
    Task Book(Guid tenant, Guid company, InboundItem item, CancellationToken ct);
}
