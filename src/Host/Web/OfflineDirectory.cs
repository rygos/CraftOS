using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Identity.Contracts.V1;

namespace CraftOS.Host;

internal sealed class OfflineDirectory(ILoginActor actor, ITenantGate gate, IOwnWorkplace staff) : IOfflineDirectory
{
    public Task<T> WithCurrent<T>(Guid tenant, Guid company, Func<Guid, string, DateTime, Task<T>> use, CancellationToken ct)
    {
        if (actor.Kind != AccessKind.Session) throw new AccountException(AccountError.Forbidden);
        return gate.WithActor(tenant, current =>
        {
            if (!Allowed(current, actor))
                throw ModuleException.Forbidden();
            // The personal workplace contract also checks calendar access and
            // company membership. The identity module receives no personnel data.
            return staff.WithOwnWorkplaceStamp(tenant, company, (stamp, changedAt) => use(current.MembershipId, stamp, changedAt), ct);
        }, ct);
    }

    internal static bool Allowed(ModuleActor current, ILoginActor actor) =>
        actor.Kind == AccessKind.Session && current.UserId == actor.UserId && current.Can(PermissionNames.ReadMobileOrders) &&
        current.Can(PermissionNames.ReadCustomers) && current.Can(PermissionNames.ReadProperties) &&
        current.Can(PermissionNames.ReadProjects) && current.Can(PermissionNames.ReadOrders);
}
