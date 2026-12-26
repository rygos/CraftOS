using System.Text.Json.Serialization;

namespace CraftOS.Projects.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegisterOrder(Guid CompanyId, string? Number, string? Title, Guid? RequestId = null,
    long? SeriesRevision = null);
public sealed record OrderEntry(Guid Id, Guid CustomerId, Guid CompanyId, string Number, string Title, DateTime OccurredAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool FromQuote = false);
public sealed record OrderHistory(OrderEntry[] Items, long Total);

public interface IOrderRegister
{
    Task<OrderEntry> Register(Guid tenantId, Guid customerId, RegisterOrder input, CancellationToken ct);
    Task<OrderEntry> Read(Guid tenantId, Guid customerId, Guid id, CancellationToken ct);
    Task<OrderHistory> History(Guid tenantId, Guid customerId, DateTime? before, Guid? beforeId, CancellationToken ct);
}
