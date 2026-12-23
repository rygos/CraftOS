namespace CraftOS.HumanResources.Contracts.V1;

// Internal module contract. The caller holds the shared personnel lock. No directory fields.
public sealed record WarningEmployee(Guid EmployeeId, Guid MembershipId, Guid BranchId);

public interface IWorkWarningStaff
{
    Task<WarningEmployee[]> Peers(Guid tenant, Guid company, Guid reviewer, CancellationToken ct);
    Task<AssignedWorkModel[]> ForDay(Guid tenant, Guid company, Guid reviewer, WarningEmployee subject,
        DateOnly day, DateOnly first, DateOnly last, CancellationToken ct);
}
