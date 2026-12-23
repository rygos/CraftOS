using CraftOS.Identity.Contracts.V1;
using CraftOS.Scheduling.Contracts.V1;

namespace CraftOS.Host;

internal sealed class DedicatedCalendarSession(RequestActor actor, IActiveSession session) : IDedicatedCalendarSession
{
    public async Task Check(bool synthetic, CancellationToken ct)
    {
        if (actor.Kind == AccessKind.Session)
        {
            await session.Check(ct);
            return;
        }
        // The opt-in loopback provider fixtures use development credentials, never a real provider.
        if (synthetic && actor.Kind == AccessKind.Development && await actor.IsKnownAccount(actor.UserId, ct))
            return;
        throw new AccountException(AccountError.Unauthorized);
    }
}
