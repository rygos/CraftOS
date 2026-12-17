using System.Text.Json.Serialization;

namespace CraftOS.CRM.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AddressInput(string? Kind, string? Street, string? PostalCode, string? City, string? Country);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AddressChoice(string? Kind, Guid AddressId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PartyChoice(string? Role, Guid PartyId);

public sealed record AddressView(Guid Id, string Kind, string Street, string PostalCode, string City, string Country,
    long Revision, bool Selected);
public sealed record PartyView(string Role, Guid PartyId, string Number, string Name, bool Archived);
public sealed record AddressBookView(Guid CustomerId, long Revision, bool CanEdit, AddressView[] Addresses, PartyView[] Parties);

public interface ICustomerAddresses
{
    Task<AddressBookView> Addresses(Guid tenantId, Guid customerId, CancellationToken ct);
    Task<AddressBookView> AddAddress(Guid tenantId, Guid customerId, long revision, AddressInput address, CancellationToken ct);
    Task<AddressBookView> UpdateAddress(Guid tenantId, Guid customerId, Guid addressId, long revision, AddressInput address,
        CancellationToken ct);
    Task<AddressBookView> SelectDestinations(Guid tenantId, Guid customerId, long revision,
        AddressChoice[]? addresses, PartyChoice[]? parties, CancellationToken ct);
}
