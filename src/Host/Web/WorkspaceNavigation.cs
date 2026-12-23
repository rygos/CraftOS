using CraftOS.Api;
using CraftOS.Context;
using static CraftOS.Identity.Contracts.V1.PermissionNames;

namespace CraftOS.Host;

internal sealed class WorkspaceNavigation(ITenantGate gate) : IWorkspaceNavigation
{
    public Task<WorkspaceAccess> Read(Guid tenantId, CancellationToken ct) =>
        gate.WithActor(tenantId, actor =>
        {
            var customers = actor.Can(ReadCustomers);
            var templates = actor.Can(ReadTemplates);
            return Task.FromResult(new WorkspaceAccess(
                Customers: customers,
                Pipeline: customers && actor.Can(ReadPipeline),
                Catalog: actor.Can(ReadCatalog),
                Documents: customers && actor.Can(ReadDocuments),
                Templates: templates,
                Costs: actor.Can(ReadEstimates) || (actor.Can(ReadCosts) && actor.Can(ReadPurchasePrices)),
                CostSources: actor.Can(ReadCosts) && actor.Can(ReadPurchasePrices),
                Projects: customers && actor.Can(ReadProjects),
                Orders: customers && actor.Can(ReadOrders),
                Staff: actor.Can(ReadStaff),
                Calendar: actor.Can(ReadCompanyCalendar) || actor.Can(ReadPersonalCalendar) || actor.Can(ReadDispatch),
                Board: actor.Can(ReadDispatch),
                Resources: actor.Can(ReadDispatch) && actor.Can(ReadResourcePlan),
                Stock: actor.Can(ReadStock) && actor.Can(ReadCatalog),
                Suppliers: actor.Can(ReadSuppliers),
                Purchases: actor.Can(ReadPurchases) && actor.Can(ReadSuppliers) &&
                    actor.Can(ReadSupplierAgreements) && actor.Can(ReadCatalog),
                Invoices: customers && actor.Can(ReadAddresses) && actor.Can(ReadInvoices),
                Quotes: customers && templates && actor.Can(ReadAddresses) && actor.Can(ReadQuotes))
            {
                OwnTimes = actor.Can(ReadOwnTimes),
                PayrollPeriods = actor.Can(ReceivePayrollPeriods),
                ProjectPeriods = actor.Can(ReceiveProjectPeriods) && customers && actor.Can(ReadProperties) &&
                    actor.Can(ReadOrders) && actor.Can(ReadProjects) && actor.Can(ReadProjectTime)
            });
        }, ct);
}
