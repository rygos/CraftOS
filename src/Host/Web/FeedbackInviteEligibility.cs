using CraftOS.Context;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Host;

// Unregistered preparation only. A positive result is a staff-scope prerequisite,
// NOT an invitation authorization, reservation, grant or proof of HR employment.
// The eventual protected use must keep the same tenant callback/lock through the
// exact release check and transaction; never cache this Boolean across requests.
internal sealed class FeedbackInviteEligibility(ITenantGate gate, IPermissionReader permissions,
    IOrderRegister orders)
{
    internal Task<bool> Check(Guid tenantId, Guid customerId, Guid companyId, Guid orderId, CancellationToken ct)
    {
        if (tenantId == Guid.Empty || customerId == Guid.Empty || companyId == Guid.Empty || orderId == Guid.Empty)
            return Task.FromResult(false);

        return gate.WithActor(tenantId, async current =>
        {
            // Creator is excluded from current targeted assignments. In particular,
            // ModuleActor.Can would implicitly grant every named right to an owner.
            if (current.Owner || current.TenantId != tenantId || current.UserId == Guid.Empty ||
                current.MembershipId == Guid.Empty || current.Companies.Count(c => c.Id == companyId) != 1 ||
                !current.Can(PermissionNames.ReadCustomers) || !current.Can(PermissionNames.ReadOrders) ||
                !current.Can(PermissionNames.ShareCase))
                return false;

            // Exactly the current actor and membership, never a caller-provided
            // identity. Effective resolves assigned roles + individual allow - deny.
            var assigned = await permissions.Effective(current.UserId, tenantId, current.MembershipId, ct);
            if (!assigned.Contains(PermissionNames.InviteFeedback, StringComparer.Ordinal))
                return false;

            // Existing order Read enters the actual current customer gate and
            // current company-scoped order query. Return only equality, never data.
            // Neither the released grant nor private invitation is queried here.
            var order = await orders.Read(tenantId, customerId, orderId, ct);
            return order.Id == orderId && order.CustomerId == customerId && order.CompanyId == companyId;
        }, ct);
    }
}
