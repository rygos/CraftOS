using System.Text.Json.Serialization;

namespace CraftOS.Purchasing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TakeProposal(Guid RequestId, long Policy, long Sequence, string? Quantity, Guid SupplierId,
    string? SupplierItem, string? UnitNet, DateOnly NeededBy);

public sealed record StockOrigin(Guid Id, long Policy, long Sequence);
public sealed record ReorderPoint(Guid Id, string Warehouse, Guid ProductId, Guid VariantId, string Number,
    string Name, string Variant, string Unit, long Policy, long Sequence, bool Enabled, string Minimum,
    string Reorder, string Target, string OnHand, string Reserved, string Available);
public sealed record RestockProposal(ReorderPoint Stock, string Incoming, string Pending, string Projected,
    string Suggested, string Status, bool BelowMinimum);

public interface IReplenishment
{
    Task<PurchasePage<RestockProposal>> List(Guid tenant, Guid company, string? warehouse, Guid? after, CancellationToken ct);
    Task<RestockProposal> Read(Guid tenant, Guid company, Guid id, CancellationToken ct);
    Task<DemandReceipt> Take(Guid tenant, Guid company, Guid id, TakeProposal input, CancellationToken ct);
}
