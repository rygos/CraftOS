namespace CraftOS.Tenancy.Contracts.V1;

public sealed record TenantEvent(long Revision, DateTime OccurredAt, Guid ActorId, Guid? SubjectId, Guid? CompanyId, string Action);
public interface ITenantAudit
{
    Task<TenantEvent[]> ReadChanges(Guid tenantId, long before, CancellationToken ct);
}
