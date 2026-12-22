namespace CraftOS.HumanResources.Contracts.V1;

// Resolve the verified membership only. Missing and ambiguous assignments both yield no employee.
public interface IOwnTimeEmployee
{
    Task<Guid?> Resolve(Guid tenant, Guid company, CancellationToken ct);
}

// One supplied binding, never a directory of staff or an inferred team assignment.
public interface ICorrectionEmployee
{
    Task<Guid?> CurrentBranch(Guid tenant, Guid company, Guid employee, Guid membership, CancellationToken ct);
}
