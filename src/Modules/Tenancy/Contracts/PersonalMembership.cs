namespace CraftOS.Tenancy.Contracts.V1;

public sealed record OwnCompanyGrant(Guid CompanyId, string CompanyName, string LegalForm, string Seat);
public sealed record OwnMembership(Guid TenantId, string TenantName, Guid MembershipId, bool Creator, OwnCompanyGrant[] Grants);

public sealed record CompanyMember(Guid UserId, Guid MembershipId);

public sealed record WorkplaceScope(BranchView[] Branches, DepartmentView[] Departments, TeamView[] Teams,
    CompanyMember[] Members);

public interface ICompanyBinding
{
    Task<Guid?> ResolveExactUser(Guid tenant, Guid company, Guid membership, CancellationToken ct);
    Task<bool> Matches(Guid tenant, Guid company, Guid user, Guid membership, CancellationToken ct);
}

public interface IPersonalMembership
{
    Task<WorkplaceScope> Workplace(Guid tenantId, Guid companyId, bool includeAccounts, CancellationToken ct);
    Task<CompanyMember[]> MembersForAssignment(Guid tenantId, CancellationToken ct);
    Task<CompanyMember[]> MembersOfCompany(Guid tenantId, Guid companyId, CancellationToken ct);
    Task<T> WithOwnMembership<T>(Guid tenantId, Func<OwnMembership, Task<T>> read, CancellationToken ct);
}
