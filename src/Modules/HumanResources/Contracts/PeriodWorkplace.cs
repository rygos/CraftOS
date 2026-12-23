namespace CraftOS.HumanResources.Contracts.V1;

// A recipient gets only their own current branch and a yes/no check of one existing assignment.
public interface IPeriodWorkplace
{
    Task<Guid?> RecipientBranch(Guid tenant, Guid company, CancellationToken ct);
    Task<bool> PayrollEmployee(Guid tenant, Guid company, Guid branch, Guid employee, CancellationToken ct);
    Task<bool> Matches(Guid tenant, Guid company, Guid branch, Guid employee, Guid membership, CancellationToken ct);
}
