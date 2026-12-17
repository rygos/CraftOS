namespace CraftOS.Tenancy.Contracts.V1;

public sealed record OwnCompanyGrant(Guid CompanyId, string CompanyName, string LegalForm, string Seat);
public sealed record OwnMembership(Guid TenantId, string TenantName, Guid MembershipId, bool Creator, OwnCompanyGrant[] Grants);

public interface IPersonalMembership
{
    Task<T> WithOwnMembership<T>(Guid tenantId, Func<OwnMembership, Task<T>> read, CancellationToken ct);
}
