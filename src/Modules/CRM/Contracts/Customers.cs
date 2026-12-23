using System.Text.Json.Serialization;

namespace CraftOS.CRM.Contracts.V1;

public enum CustomerError { Invalid, Forbidden, NotFound, Conflict, Unavailable }
public sealed class CustomerException(CustomerError error) : Exception
{
    public CustomerError Error { get; } = error;
}

public sealed record CustomerRights(bool EditCustomers, bool ReadContacts, bool EditContacts,
    bool ReadAddresses, bool EditAddresses, PropertyRights Properties, ActivityRights Activity);
public sealed record CustomerScope(Guid TenantId, Guid ActorId, Guid MembershipId, CustomerRights Rights,
    CustomerCompany[] Companies, bool Creator);
public interface ICustomerAccess
{
    Task<T> WithAccess<T>(Guid tenantId, Func<CustomerScope, Task<T>> action, CancellationToken ct);
}

public sealed record CustomerSummary(Guid Id, string Number, string Kind, string Name, long Revision, bool Archived);
public sealed record ContactView(Guid Id, string Name, string? Email, string? Phone, long Revision);
public sealed record CustomerDetail(CustomerSummary Customer, CustomerRights Rights,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ContactView[]? Contacts,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CustomerSummary? MergedInto,
    bool CanConsolidate, bool NumberImmutable = false);
public sealed record CustomerPage(CustomerSummary[] Items, Guid? Next, CustomerRights Rights);
public sealed record CustomerCount(string Kind, int Count);
public sealed record ContactPage(ContactView[] Items, Guid? Next);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ContactInput(Guid? Id, string? Name, string? Email, string? Phone);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CustomerInput(string? Number, string? Kind, string? Name, ContactInput[]? Contacts);

public sealed record DirectoryMatch(Guid Id, string Number, string Name, string? Contact);
public sealed record DirectoryMatches(int Total, DirectoryMatch[] Items);

public interface ICustomers : ICustomerAddresses
{
    Task<DirectoryMatches> Directory(Guid tenantId, string terms, int skip, int take, CancellationToken ct);
    Task<CustomerCount[]> Counts(Guid tenantId, CancellationToken ct);
    Task<CustomerPage> Search(Guid tenantId, string? term, string? kind, bool archived, Guid? after, CancellationToken ct);
    Task<CustomerDetail> Read(Guid tenantId, Guid id, CancellationToken ct);
    Task<CustomerDetail> Create(Guid tenantId, Guid requestId, CustomerInput input, CancellationToken ct);
    Task<CustomerDetail> Update(Guid tenantId, Guid id, long revision, CustomerInput input, CancellationToken ct);
    Task<CustomerDetail> SetArchived(Guid tenantId, Guid id, long revision, bool archived, CancellationToken ct);
    Task<ContactPage> FindContacts(Guid tenantId, string? term, Guid? after, CancellationToken ct);
    Task<ContactView> UpdateContact(Guid tenantId, Guid contactId, long revision, string? name, string? email, string? phone,
        CancellationToken ct);
}
