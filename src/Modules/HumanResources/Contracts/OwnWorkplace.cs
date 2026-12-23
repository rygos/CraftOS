namespace CraftOS.HumanResources.Contracts.V1;

// Keeps the personal workplace stable for a scoped read, without disclosing personnel data.
public interface IOwnWorkplace
{
    Task<T> WithOwnWorkplaceStamp<T>(Guid tenant, Guid company, Func<string, DateTime, Task<T>> read, CancellationToken ct);
    Task<T> WithOwnWorkplace<T>(Guid tenant, Guid company, Func<Task<T>> read, CancellationToken ct);
}
