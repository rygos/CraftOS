namespace CraftOS.Tenancy.Contracts.V1;

public sealed record AccountTenants(Guid UserId, Guid[] TenantIds);
public sealed record TenantChoice(Guid Id, string Name);
public sealed record TenantChoices(TenantChoice[] Items, Guid? Next);
public sealed record TenantView(Guid Id, string Name, long Revision, bool CanManage, Guid[] Members,
    bool CanRename, bool CanEditGroups)
{
    public TenantMemberIdentity[] MemberIdentities { get; init; } = [];
}
public sealed record TenantMemberIdentity(Guid Id, string DisplayName, string Handle);

// The host resolves only the exact membership IDs from the locked owner view.
public interface ITenantMemberLabels
{
    Task<TenantMemberIdentity[]> Read(Guid[] members, CancellationToken ct);
}
public sealed record TenantPermissions(bool Rename, bool EditGroups);

public enum Reason { Invalid, NotFound, Forbidden, Conflict }
public sealed class TenantException(Reason reason) : Exception
{
    public Reason Reason { get; } = reason;
}

// Supplied by the host for the lifetime of one request, never bound from a DTO.
public interface ITenantActor
{
    Guid UserId { get; }
    bool CanCreate { get; }
    Guid? TokenMembershipId { get; }
    Task<bool> IsKnownAccount(Guid id, CancellationToken ct);
    Task<TenantPermissions> Permissions(Guid tenantId, Guid membershipId, CancellationToken ct);
}

public interface ITenants
{
    Task<AccountTenants> List(CancellationToken ct);
    Task<TenantChoices> Choices(Guid? after, CancellationToken ct);
    Task<TenantView> Create(Guid requestId, string? name, CancellationToken ct);
    Task<TenantView> Read(Guid id, CancellationToken ct);
    Task<Guid> MembershipId(Guid id, CancellationToken ct);
    Task<T> WithMemberDirectory<T>(Guid tenantId, Func<IReadOnlyDictionary<Guid, Guid>, Task<T>> action, CancellationToken ct);
    Task<TenantView> Rename(Guid id, long revision, string? name, CancellationToken ct);
    Task<TenantView> SetMember(Guid id, long revision, Guid userId, bool include, CancellationToken ct);
}
