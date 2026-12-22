namespace CraftOS.HumanResources.Contracts.V1;

// Resolve the verified membership only. Missing and ambiguous assignments both yield no employee.
public interface IOwnTimeEmployee
{
    Task<Guid?> Resolve(Guid tenant, Guid company, CancellationToken ct);
}
