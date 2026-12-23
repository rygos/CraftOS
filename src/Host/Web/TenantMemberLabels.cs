using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class TenantMemberLabels(RequestActor actor, IActiveSession session, IAccountRegistry accounts)
    : ITenantMemberLabels
{
    public async Task<TenantMemberIdentity[]> Read(Guid[] members, CancellationToken ct)
    {
        if (!members.Contains(actor.UserId) || actor.UserId == Guid.Empty)
            throw new AccountException(AccountError.Forbidden);
        await Check(ct);
        var labels = await accounts.ActiveMemberLabels(actor.UserId, members, ct);
        // Membership stays locked in Tenancy; revalidate the real session after any Identity wait.
        await Check(ct);
        return members.Where(labels.ContainsKey)
            .Select(id => new TenantMemberIdentity(id, labels[id].DisplayName, labels[id].Handle)).ToArray();
    }

    private Task Check(CancellationToken ct) => actor.Kind switch
    {
        AccessKind.Session => session.Check(ct),
        AccessKind.Development => actor.CheckDevelopmentAccount(ct),
        _ => throw new AccountException(AccountError.Forbidden)
    };
}
