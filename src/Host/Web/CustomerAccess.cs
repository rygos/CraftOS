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
            var grants = current.Creator ? Array.Empty<string>() :
                await permissions.Effective(actor.UserId, tenantId, current.MembershipId, ct);
            bool Can(string permission) => current.Creator || grants.Contains(permission);
            if (!Can(PermissionNames.ReadCustomers)) throw new CustomerException(CustomerError.Forbidden);
            var contact = Can(PermissionNames.ReadContacts);
            var edit = Can(PermissionNames.EditCustomers);
            var addresses = Can(PermissionNames.ReadAddresses);
            var properties = Can(PermissionNames.ReadProperties);
            var relations = properties && Can(PermissionNames.ReadRelations);
            var editProperties = properties && Can(PermissionNames.EditProperties);
            var contracts = Can(PermissionNames.ReadOrders) && Can(PermissionNames.ReadContracts);
            var securities = contracts && Can(PermissionNames.ReadSecurities);
            var inspections = properties && Can(PermissionNames.ReadProjects) && Can(PermissionNames.ReadInspections);
            var activity = new ActivityRights(
                Can(PermissionNames.ReadHistory),
                Can(PermissionNames.ReadOrders),
                Can(PermissionNames.ReadOrders) && Can(PermissionNames.EditOrders),
                Can(PermissionNames.ReadMessages),
                Can(PermissionNames.ReadMessages) && Can(PermissionNames.EditMessages),
                Can(PermissionNames.ReadMessages) && Can(PermissionNames.ReadTenantMessages),
                Can(PermissionNames.ReadMessages) && Can(PermissionNames.EditMessages) &&
                    Can(PermissionNames.ReadTenantMessages) && Can(PermissionNames.EditTenantMessages),
                Can(PermissionNames.ReadNotes),
                Can(PermissionNames.ReadNotes) && Can(PermissionNames.EditNotes),
                Can(PermissionNames.ReadPrices),
                Can(PermissionNames.ReadPrices) && Can(PermissionNames.EditPrices),
                Can(PermissionNames.ReadPipeline),
                Can(PermissionNames.ReadPipeline) && Can(PermissionNames.EditPipeline),
                Can(PermissionNames.CheckCredit),
                Can(PermissionNames.ReadFeedback),
                Can(PermissionNames.ReadFeedback) && Can(PermissionNames.EditFeedback),
                Can(PermissionNames.ReadOrders) && Can(PermissionNames.ShareCase),
                Can(PermissionNames.ReadProjects),
                Can(PermissionNames.ReadProjects) && Can(PermissionNames.EditProjects),
                Can(PermissionNames.ReadOrders) && addresses && Can(PermissionNames.ReadQuotes) &&
                    Can(PermissionNames.ReadTemplates),
                Can(PermissionNames.ReadOrders) && Can(PermissionNames.ManageOrderNumbers),
                Can(PermissionNames.ReadOrders) && addresses && Can(PermissionNames.ConfirmOrders),
                Can(PermissionNames.ReadOrders) && addresses && Can(PermissionNames.ShareCase) &&
                    Can(PermissionNames.SendOrderConfirmations),
                Can(PermissionNames.ReadProjects) && Can(PermissionNames.ReadProjectTime),
                Can(PermissionNames.ReadProjects) && Can(PermissionNames.ReadProjectCosts),
                Can(PermissionNames.ReadProjects) && Can(PermissionNames.MaintainProjectValues),
                Can(PermissionNames.ReadProjects) && Can(PermissionNames.AuthorizeProjectValues),
                Can(PermissionNames.ReadProjects) && Can(PermissionNames.ManageContractors),
                Can(PermissionNames.ReadProjects) && Can(PermissionNames.CloseProjects),
                Can(PermissionNames.ReadProjects) && Can(PermissionNames.ManageDeadlines),
                Can(PermissionNames.ReadProjects) && Can(PermissionNames.ReviewDeadlines),
                Can(PermissionNames.ReadInternalTasks),
                Can(PermissionNames.ReadInternalTasks) && Can(PermissionNames.EditInternalTasks),
                contracts, contracts && Can(PermissionNames.EditContracts),
                contracts && Can(PermissionNames.ShareCase) && Can(PermissionNames.SendContracts),
                securities, securities && Can(PermissionNames.ManageSecurities),
                securities && Can(PermissionNames.ReadDeeds), securities && Can(PermissionNames.ReleaseSecurities),
                securities && Can(PermissionNames.PaySecurities),
                inspections, inspections && Can(PermissionNames.RecordInspections),
                inspections && Can(PermissionNames.ReadInspectionProof),
                inspections && Can(PermissionNames.ManageDefects), inspections && Can(PermissionNames.ReportRepairs),
                inspections && Can(PermissionNames.VerifyRepairs), inspections && Can(PermissionNames.ManageWarranty),
                inspections && Can(PermissionNames.ReadDocuments) && Can(PermissionNames.TeamDocuments));
            var rights = new CustomerRights(edit, contact, contact && Can(PermissionNames.EditContacts),
                addresses, addresses && edit && Can(PermissionNames.EditAddresses),
                new(properties, editProperties, relations,
                    editProperties && relations && Can(PermissionNames.EditRelations)), activity);
            return await action(new(tenantId, actor.UserId, current.MembershipId, rights,
                current.Grants.Select(c => new CustomerCompany(c.CompanyId, c.CompanyName)).ToArray(), current.Creator));
        }, ct);
}
