namespace CraftOS.Identity.Contracts.V1;

public static class PermissionNames
{
    public const string RenameTenant = "tenant.rename";
    public const string EditGroups = "groups.edit";
    public const string ReadCustomers = "crm.customers.read";
    public const string EditCustomers = "crm.customers.edit";
    public const string ReadContacts = "crm.contacts.read";
    public const string EditContacts = "crm.contacts.edit";
    public const string ReadAddresses = "crm.addresses.read";
    public const string EditAddresses = "crm.addresses.edit";
    public const string ReadProperties = "crm.properties.read";
    public const string EditProperties = "crm.properties.edit";
    public const string ReadRelations = "crm.relations.read";
    public const string EditRelations = "crm.relations.edit";

    public static bool Known(string? value) => value is RenameTenant or EditGroups
        or ReadCustomers or EditCustomers or ReadContacts or EditContacts or ReadAddresses or EditAddresses
        or ReadProperties or EditProperties or ReadRelations or EditRelations;
}

public sealed record RoleView(Guid Id, string Name, string[] Permissions);
public sealed record MemberRights(Guid UserId, Guid MembershipId, Guid[] RoleIds, string[] Allow, string[] Deny, string[] Effective);
public sealed record PermissionView(long Revision, RoleView[] Roles, MemberRights[] Members);
public sealed record NetworkView(long Revision, string[] Allow, string[] Deny);

public interface IPermissionReader
{
    Task<string[]> Effective(Guid userId, Guid tenantId, Guid membershipId, CancellationToken ct);
}

// The host keeps the verified tenant and its membership bindings stable throughout the operation.
public interface IRoleAdministration
{
    Task<T> WithDirectory<T>(Guid tenantId, Func<IReadOnlyDictionary<Guid, Guid>, Task<T>> action, CancellationToken ct);
}

public interface IPermissions
{
    Task<PermissionView> Read(Guid tenantId, CancellationToken ct);
    Task<PermissionView> SaveRole(Guid tenantId, long revision, Guid? id, string? name, string[]? permissions, CancellationToken ct);
    Task<PermissionView> Assign(Guid tenantId, long revision, Guid userId, Guid membershipId,
        Guid[]? roleIds, string[]? allow, string[]? deny, CancellationToken ct);
}

public interface INetworkPolicy
{
    Task<bool> Admits(string? peer, CancellationToken ct);
    Task<NetworkView> Read(CancellationToken ct);
    Task<NetworkView> Save(string? peer, long revision, string[]? allow, string[]? deny, CancellationToken ct);
}
