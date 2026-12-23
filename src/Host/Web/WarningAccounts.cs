using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;
using CraftOS.TimeTracking.Contracts.V1;

namespace CraftOS.Host;

internal sealed class WarningAccounts(IPersonalMembership membership, IAccountRegistry accounts, RequestActor actor)
    : IWarningAccounts
{
    public async Task<IReadOnlyDictionary<Guid, Guid>> Members(Guid tenant, Guid company, Guid[] memberships,
        CancellationToken ct)
    {
        var selected = memberships.ToHashSet();
        var companyMembers = (await membership.Workplace(tenant, company, true, ct)).Members;
        return companyMembers.Where(m => selected.Contains(m.MembershipId))
            .ToDictionary(m => m.MembershipId, m => m.UserId);
    }

    public Task<bool> Enabled(Guid user, CancellationToken ct) => accounts.IsEnabled(actor.UserId, user, ct);
}
