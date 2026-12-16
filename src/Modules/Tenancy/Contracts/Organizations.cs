namespace CraftOS.Tenancy.Contracts.V1;

public sealed record GroupView(Guid Id, string Name);
public sealed record CompanyItem(Guid Id, string Name, Guid? GroupId);
public sealed record BranchView(Guid Id, string Code, string Name);
public sealed record DepartmentView(Guid Id, string Name, Guid? BranchId);
public sealed record TeamView(Guid Id, string Name, Guid? DepartmentId);
public sealed record CompanyAccessView(Guid UserId, bool CanRead);
public sealed record CompanyView(Guid Id, string Name, Guid? GroupId, string LegalForm, string Seat,
    CompanyAccessView[] Access, BranchView[] Branches, DepartmentView[] Departments, TeamView[] Teams);
public sealed record OrganizationView(long Revision, GroupView[] Groups, CompanyItem[] Companies, CompanyView? Selected);

public abstract record OrganizationChange
{
    private OrganizationChange() { }

    public sealed record SaveGroup(Guid? Id, string? Name) : OrganizationChange;
    public sealed record SaveCompany(Guid? Id, string? Name, Guid? GroupId, string? LegalForm, string? Seat) : OrganizationChange;
    public sealed record SaveBranch(Guid CompanyId, Guid? Id, string? Code, string? Name) : OrganizationChange;
    public sealed record SaveDepartment(Guid CompanyId, Guid? Id, string? Name, Guid? BranchId) : OrganizationChange;
    public sealed record SaveTeam(Guid CompanyId, Guid? Id, string? Name, Guid? DepartmentId) : OrganizationChange;
    public sealed record SetAccess(Guid CompanyId, Guid UserId, bool Include) : OrganizationChange;
}

public interface IOrganizations
{
    Task<OrganizationView> ReadOrganization(Guid tenantId, Guid? companyId, CancellationToken ct);
    Task<OrganizationView> ChangeOrganization(Guid tenantId, long revision, OrganizationChange change, CancellationToken ct);
}
