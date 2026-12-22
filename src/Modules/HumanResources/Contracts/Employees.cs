namespace CraftOS.HumanResources.Contracts.V1;

public sealed record StaffCompany(Guid Id, string Name);
public sealed record StaffAccess(StaffCompany[] Companies, bool CanEdit, bool CanLink)
{
    public bool CanReadWorkModels { get; init; }
    public bool CanEditWorkModels { get; init; }
    public bool CanReadAbsences { get; init; }
    public bool CanEditAbsences { get; init; }
    public bool CanReadQualifications { get; init; }
    public bool CanEditQualifications { get; init; }
    public bool CanManageQualifications { get; init; }
}
public sealed record StaffBranch(Guid Id, string Code, string Name);
public sealed record StaffTeam(Guid Id, string Name, Guid? BranchId);
public sealed record StaffAccount(Guid MembershipId, string Name);
public sealed record Workplace(StaffBranch[] Branches, StaffTeam[] Teams, StaffAccount[] Accounts);

public sealed record EmployeeDetails(string? Name, string? Job, Guid? BranchId, Guid? TeamId, bool? Active,
    Guid? MembershipId, bool ChangeAccount = false);
public sealed record RegisterEmployee(string? Number, EmployeeDetails? Details);
public sealed record ReviseEmployee(long Revision, EmployeeDetails? Details);
public sealed record EmployeeView(Guid Id, string Number, long Revision, string Name, string Job, Guid? BranchId,
    Guid? TeamId, bool Active, Guid? MembershipId, DateTime ChangedAt);
public sealed record StaffPage(Workplace Workplace, EmployeeView[] Employees, Guid? Next, int ActiveCount, int InactiveCount);

public interface IWorkplaceDirectory
{
    Task<Workplace> Read(Guid tenant, Guid company, bool includeAccounts, CancellationToken ct);
}

public interface IEmployeeDirectory
{
    Task<StaffAccess> Access(Guid tenant, CancellationToken ct);
    Task<StaffPage> List(Guid tenant, Guid company, string? term, bool? active, Guid? after, CancellationToken ct);
    Task<EmployeeView> Register(Guid tenant, Guid company, RegisterEmployee input, CancellationToken ct);
    Task<EmployeeView> Revise(Guid tenant, Guid company, Guid id, ReviseEmployee input, CancellationToken ct);
}

public sealed record PlanningPerson(Guid Id, string Name, string Number, string Job, Guid? BranchId, Guid? TeamId,
    bool Active, bool Self);
public sealed record PlanningRoster(PlanningPerson[] People, StaffBranch[] Branches, StaffTeam[] Teams);

public interface IPlanningRoster
{
    Task<PlanningRoster> Read(Guid tenant, Guid company, CancellationToken ct);
}

public sealed record QualificationCheck(Guid EmployeeId, Guid QualificationId, DateTimeOffset Start,
    DateTimeOffset EndExclusive);

public interface IPlanningQualifications
{
    Task<QualificationLabel[]> Choices(Guid tenant, Guid company, CancellationToken ct);
    Task<bool[]> Check(Guid tenant, Guid company, QualificationCheck[] checks, CancellationToken ct);
    Task<bool> Covers(Guid tenant, Guid company, Guid employeeId, Guid qualificationId,
        DateTimeOffset start, DateTimeOffset endExclusive, CancellationToken ct);
}
