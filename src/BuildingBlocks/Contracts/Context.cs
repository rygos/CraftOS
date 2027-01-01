namespace CraftOS.Context;

public enum Failure { Invalid, Forbidden, NotFound, Conflict, Unavailable }

public sealed class ModuleException(Failure failure) : Exception
{
    public Failure Failure { get; } = failure;
    public static ModuleException Invalid() => new(Failure.Invalid);
    public static ModuleException Forbidden() => new(Failure.Forbidden);
    public static ModuleException Missing() => new(Failure.NotFound);
    public static ModuleException Conflict() => new(Failure.Conflict);
    public static ModuleException Unavailable() => new(Failure.Unavailable);
}

public sealed record ModuleCompany(Guid Id, string Name);

public sealed class ModuleActor(Guid tenantId, Guid userId, Guid membershipId, bool owner, IReadOnlySet<string> permissions,
    IReadOnlyList<ModuleCompany>? companies = null)
{
    public Guid TenantId { get; } = tenantId;
    public Guid UserId { get; } = userId;
    public Guid MembershipId { get; } = membershipId;
    public bool Owner => owner;
    public IReadOnlyList<ModuleCompany> Companies { get; } = companies ?? [];
    // Ownership and generic snapshots cannot authorize transfer votes or
    // the assignment-only publication right.
    public bool Can(string permission) => permission switch
    {
        "fieldservice.checklists.publish" => false,
        "timetracking.transfer.payroll.original.vote" or "timetracking.transfer.payroll.new.vote" or
        "timetracking.transfer.projects.original.vote" or "timetracking.transfer.projects.new.vote" => false,
        _ => owner || permissions.Contains(permission)
    };
}

// The host keeps the verified membership stable for the duration of the callback.
public interface ITenantGate
{
    Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct);
}
