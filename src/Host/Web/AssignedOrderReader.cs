using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Host;

// Internal only. A valid personal branch cannot prove an order's branch.
// Do not expose this projection until the order assignment policy is defined.
internal sealed class AssignedOrderReader(RequestActor actor, IOwnWorkplace staff, IAssignedOrders orders)
{
    internal Task<AssignedOrderPage> Read(Guid tenant, Guid company, Guid customer, Guid project,
        AssignedOrderCursor? after, CancellationToken ct)
    {
        if (actor.Kind != AccessKind.Session) throw ModuleException.Forbidden();
        if (tenant == Guid.Empty || company == Guid.Empty || customer == Guid.Empty || project == Guid.Empty)
            throw ModuleException.Invalid();
        return staff.WithOwnWorkplace(tenant, company, () =>
            orders.WithAssignedOrders(tenant, company, customer, project, after, Task.FromResult, ct), ct);
    }
}
