using System.Text.Json.Serialization;

namespace CraftOS.CRM.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConfirmMerge(Guid SourceId, long SourceRevision, long TargetRevision, string? SourceNumber,
    bool Confirmed);

public sealed record CustomerMatches(CustomerSummary[] Items, Guid? Next);

public interface ICustomerConsolidation
{
    Task<CustomerMatches> Candidates(Guid tenantId, Guid targetId, Guid? after, CancellationToken ct);
    Task<CustomerMatches> Sources(Guid tenantId, Guid targetId, Guid? after, CancellationToken ct);
    Task<CustomerDetail> Merge(Guid tenantId, Guid targetId, ConfirmMerge request, CancellationToken ct);
}
