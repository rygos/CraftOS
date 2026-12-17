using System.Text.Json.Serialization;
using CraftOS.CRM.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveCustomerAddress(long Revision, [property: JsonRequired] AddressInput Address);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SelectCustomerDestinations(long Revision, AddressChoice[]? Addresses, PartyChoice[]? Parties);

internal static class AddressEndpoints
{
    internal static void MapCustomerAddresses(this RouteGroupBuilder crm)
    {
        var addresses = crm.MapGroup("/customers/{customerId:guid}/addresses");
        addresses.MapGet("", (Guid tenantId, Guid customerId, ICustomers service, CancellationToken ct) =>
            service.Addresses(tenantId, customerId, ct));
        addresses.MapPost("", (Guid tenantId, Guid customerId, SaveCustomerAddress body, ICustomers service,
            CancellationToken ct) => service.AddAddress(tenantId, customerId, body.Revision, body.Address, ct));
        addresses.MapPut("/{addressId:guid}", (Guid tenantId, Guid customerId, Guid addressId, SaveCustomerAddress body,
            ICustomers service, CancellationToken ct) =>
            service.UpdateAddress(tenantId, customerId, addressId, body.Revision, body.Address, ct));
        addresses.MapPut("/selection", (Guid tenantId, Guid customerId, SelectCustomerDestinations body,
            ICustomers service, CancellationToken ct) =>
            service.SelectDestinations(tenantId, customerId, body.Revision, body.Addresses, body.Parties, ct));
    }
}
