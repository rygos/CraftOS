using CraftOS.Context;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class TenantGate(IPersonalMembership membership, RequestActor actor, IPermissionReader permissions)
    : ITenantGate
{
    public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
        membership.WithOwnMembership(tenantId, async current =>
        {
            if (current.TenantId != tenantId || actor.UserId == Guid.Empty || current.MembershipId == Guid.Empty)
                throw ModuleException.Forbidden();
            var allowed = current.Creator ? [] :
                await permissions.Effective(actor.UserId, tenantId, current.MembershipId, ct);
            return await action(new ModuleActor(tenantId, actor.UserId, current.MembershipId, current.Creator,
                allowed.ToHashSet(StringComparer.Ordinal), current.Grants.Select(company =>
                    new ModuleCompany(company.CompanyId, company.CompanyName)).ToArray()));
        }, ct);
}
