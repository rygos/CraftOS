using CraftOS.CustomerPortal.Contracts.V1;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Sales.Contracts.V1;

namespace CraftOS.Host;

internal sealed class PortalPrincipal(RequestActor actor) : IPortalPrincipal, IQuotePrincipal
{
    public Guid SessionUser => actor.Kind == AccessKind.Session ? actor.UserId : Guid.Empty;
    public Task<bool> IsEnabled(Guid userId, CancellationToken ct) => actor.IsKnownAccount(userId, ct);
}
