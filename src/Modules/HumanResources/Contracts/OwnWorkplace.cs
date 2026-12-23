namespace CraftOS.HumanResources.Contracts.V1;

// Keeps the personal workplace stable for a scoped read, without disclosing personnel data.
public interface IOwnWorkplace
{
    Task<T> WithOwnWorkplaceStamp<T>(Guid tenant, Guid company, Func<string, DateTime, Task<T>> read, CancellationToken ct);
    Task<T> WithOwnWorkplace<T>(Guid tenant, Guid company, Func<Task<T>> read, CancellationToken ct);
}

// Internal callback for own attendance only. Returns the one active person and
// the existing opaque workplace stamp under the same personnel lock; never a
// roster or a caller-selected employee. The host checks both sets of rights.
public interface IOwnAttendanceWorkplace
{
    Task<T> WithOwnAttendanceWorkplace<T>(Guid tenant, Guid company, Func<Guid, string, Task<T>> read, CancellationToken ct);
}
