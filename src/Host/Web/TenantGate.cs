using CraftOS.Context;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class TenantGate(IPersonalMembership membership, RequestActor actor, IPermissionReader permissions)
    : ITenantGate
{
    private ModuleActor? active;

    // Feedback starts a new outer tenant callback after the release lock.
    // Reject a pre-existing callback or a gate from another authenticated request.
    internal bool CanEnterFeedback(RequestActor request) => ReferenceEquals(actor, request) && active is null;

    public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct)
    {
        if (active is { } held)
        {
            ct.ThrowIfCancellationRequested();
            if (held.TenantId != tenantId || held.UserId != actor.UserId) throw ModuleException.Forbidden();
            return action(held);
        }
        return membership.WithOwnMembership(tenantId, async current =>
        {
            if (current.TenantId != tenantId || actor.UserId == Guid.Empty || current.MembershipId == Guid.Empty)
                throw ModuleException.Forbidden();
            var allowed = current.Creator ? [] :
                await permissions.Effective(actor.UserId, tenantId, current.MembershipId, ct);
            active = new ModuleActor(tenantId, actor.UserId, current.MembershipId, current.Creator,
                allowed.ToHashSet(StringComparer.Ordinal), current.Grants.Select(company =>
                    new ModuleCompany(company.CompanyId, company.CompanyName)).ToArray());
            try
            {
                return await action(active);
            }
            finally
            {
                active = null;
            }
        }, ct);
    }
}
