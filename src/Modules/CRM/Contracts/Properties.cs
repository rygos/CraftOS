using System.Text.Json.Serialization;

namespace CraftOS.CRM.Contracts.V1;

public sealed record PropertyRights(bool Read, bool Edit, bool ReadRelations, bool EditRelations);
public sealed record PropertyRow(Guid Id, Guid CustomerId, string Number, string Name, long Revision, bool Archived);
public sealed record PropertyPage(PropertyRow[] Items, Guid? Next, PropertyRights Rights);
public sealed record PropertyNode(Guid Id, Guid? ParentId, string Kind, string Name);
public sealed record PropertyRelation(Guid Id, string Role, Guid CustomerId, string Number, string Name,
    DateOnly Since, DateOnly? Until);
public sealed record PropertyView(PropertyRow Property, string CustomerName, PropertyNode[] Nodes, PropertyRights Rights,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PropertyRelation[]? Relations);

public sealed record PropertyReference(Guid TenantId, Guid CustomerId, Guid PropertyId, string CustomerNumber,
    string CustomerName, string PropertyNumber, string PropertyName, long CustomerRevision, long PropertyRevision);

public delegate Task<Guid[]> ActiveSiteSet(Guid[] siteIds);

// Internal read projection for one exact selected active customer/site. Names
// and revisions are observations, not access tokens or current-write authority.
public sealed record ActiveSiteLabels(Guid CustomerId, Guid SiteId, string CustomerName, long CustomerRevision,
    string SiteName, long SiteRevision);

public interface IPropertyReferenceReader
{
    Task<T> WithActiveSiteLabels<T>(Guid tenantId, Guid customerId, Guid siteId,
        Func<CustomerScope, Func<Task<bool>>, Func<Task<ActiveSiteLabels?>>, Task<T>> read, CancellationToken ct);
    Task<T> WithActiveSiteSets<T>(Guid tenantId, Guid[] customers,
        Func<CustomerScope, IReadOnlyDictionary<Guid, ActiveSiteSet>, Task<T>> read, CancellationToken ct);
    Task<T> WithActiveSites<T>(Guid tenantId, Guid customerId, Func<CustomerScope,
        Func<Guid[], Task<Guid[]>>, Task<T>> action, CancellationToken ct);
    Task<PropertyReference> Resolve(Guid tenantId, Guid customerId, Guid propertyId, CancellationToken ct);
}

public interface IProperties
{
    Task<PropertyPage> Properties(Guid tenantId, Guid customerId, bool archived, Guid? after, CancellationToken ct);
    Task<PropertyView> Property(Guid tenantId, Guid propertyId, CancellationToken ct);
    Task<PropertyView> AddProperty(Guid tenantId, Guid customerId, string? number, string? name, CancellationToken ct);
    Task<PropertyView> AddProperty(Guid tenantId, Guid customerId, string? number, string? name, Guid? requestId, CancellationToken ct);
    Task<PropertyView> RenameProperty(Guid tenantId, Guid propertyId, long revision, string? name, CancellationToken ct);
    Task<PropertyView> ArchiveProperty(Guid tenantId, Guid propertyId, long revision, bool archived, CancellationToken ct);
    Task<PropertyView> AddNode(Guid tenantId, Guid propertyId, long revision, Guid? parentId, string? kind,
        string? name, CancellationToken ct);
    Task<PropertyView> RenameNode(Guid tenantId, Guid propertyId, long revision, Guid nodeId, string? name, CancellationToken ct);
    Task<PropertyView> RemoveNode(Guid tenantId, Guid propertyId, long revision, Guid nodeId, CancellationToken ct);
    Task<PropertyView> ChangeRelation(Guid tenantId, Guid propertyId, long revision, string? role, Guid? customerId,
        DateOnly since, CancellationToken ct);
}
