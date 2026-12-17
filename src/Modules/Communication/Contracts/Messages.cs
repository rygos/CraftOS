using System.Text.Json.Serialization;

namespace CraftOS.Communication.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecordMessage(Guid RequestId, [property: JsonRequired] Guid? CompanyId, string? Subject,
    string? Body, [property: JsonRequired] bool Private);
public sealed record MessageHeader(Guid Id, Guid CustomerId, Guid? CompanyId, string Subject, bool Private, DateTime OccurredAt);
public sealed record MessageEntry(MessageHeader Message, string Body);
public sealed record MessageHistory(MessageHeader[] Items, long Total);

public interface IMessageStore
{
    Task<MessageEntry> Record(Guid tenantId, Guid customerId, RecordMessage input, CancellationToken ct);
    Task<MessageEntry> Read(Guid tenantId, Guid customerId, Guid id, CancellationToken ct);
    Task<MessageHistory> History(Guid tenantId, Guid customerId, DateTime? before, Guid? beforeId, CancellationToken ct);
}
