using CraftOS.CRM.Contracts.V1;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class CustomerAccess(IPersonalMembership membership, RequestActor actor, IPermissionReader permissions)
    : ICustomerAccess
{
    public Task<T> WithAccess<T>(Guid tenantId, Func<CustomerScope, Task<T>> action, CancellationToken ct) =>
        membership.WithOwnMembership(tenantId, async current =>
        {
            if (current.TenantId != tenantId || actor.UserId == Guid.Empty || current.MembershipId == Guid.Empty)
                throw new CustomerException(CustomerError.Forbidden);
            var rights = new CustomerRights(true, true, true, true, true, new(true, true, true, true));
            if (!current.Creator)
            {
                var grants = await permissions.Effective(actor.UserId, tenantId, current.MembershipId, ct);
                if (!grants.Contains(PermissionNames.ReadCustomers))
                    throw new CustomerException(CustomerError.Forbidden);
                var contact = grants.Contains(PermissionNames.ReadContacts);
                var edit = grants.Contains(PermissionNames.EditCustomers);
                var addresses = grants.Contains(PermissionNames.ReadAddresses);
                var properties = grants.Contains(PermissionNames.ReadProperties);
                var relations = properties && grants.Contains(PermissionNames.ReadRelations);
                var editProperties = properties && grants.Contains(PermissionNames.EditProperties);
                rights = new(edit, contact,
                    contact && grants.Contains(PermissionNames.EditContacts), addresses,
                    addresses && edit && grants.Contains(PermissionNames.EditAddresses),
                    new(properties, editProperties, relations,
                        editProperties && relations && grants.Contains(PermissionNames.EditRelations)));
            }
            return await action(new(tenantId, actor.UserId, current.MembershipId, rights));
        }, ct);
}
