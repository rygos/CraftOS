using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;
using CraftOS.TimeTracking.Contracts.V1;

namespace CraftOS.Host;

internal sealed class TimeCorrectionScope(ICompanyBinding binding, ICorrectionEmployee staff,
    IAccountRegistry accounts, RequestActor actor) : ICorrectionScope
{
    public async Task<Guid?> Branch(Guid tenant, Guid company, Guid employee, Guid user, Guid membership,
        CancellationToken ct)
    {
        if (!await binding.Matches(tenant, company, user, membership, ct) ||
            !await accounts.IsEnabled(actor.UserId, user, ct)) return null;
        return await staff.CurrentBranch(tenant, company, employee, membership, ct);
    }
}
