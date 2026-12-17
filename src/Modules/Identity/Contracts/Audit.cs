namespace CraftOS.Identity.Contracts.V1;

public enum Refusal { Authorization, Network, TokenScope }
public sealed record AuditRights(Guid? MembershipId, Guid[] RoleIds, string[] Allow, string[] Deny);
public sealed record IdentityEvent(string Position, DateTime OccurredAt, Guid ActorId, Guid? TargetId,
    string Action, string Outcome, long? Revision, AuditRights? Rights);

public interface IIdentityAudit
{
    Task<IdentityEvent[]> Read(Guid? tenantId, string source, DateTime before, string position, CancellationToken ct);
    Task Refused(Refusal reason, CancellationToken ct);
}
