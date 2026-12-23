using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Payroll.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;
using CraftOS.TimeTracking.Contracts.V1;

namespace CraftOS.Host;

internal sealed class PeriodDeliveryScope(IPeriodWorkplace workplace, ICompanyBinding binding, IAccountRegistry accounts,
    RequestActor actor, IActiveSession session) : IPeriodDeliveryScope, IPayrollPeriodScope, IProjectPeriodScope
{
    public Task CheckSession(CancellationToken ct) => actor.Kind switch
    {
        AccessKind.Session => session.Check(ct),
        AccessKind.Development => actor.CheckDevelopmentAccount(ct),
        _ => throw new AccountException(AccountError.Forbidden)
    };

    public async Task<Guid?> Branch(Guid tenant, Guid company, CancellationToken ct) =>
        await accounts.IsEnabled(actor.UserId, actor.UserId, ct) ? await workplace.RecipientBranch(tenant, company, ct) : null;

    public async Task<bool> CanReceive(Guid tenant, Guid company, Guid branch, Guid employee, CancellationToken ct) =>
        await Branch(tenant, company, ct) == branch &&
        await workplace.PayrollEmployee(tenant, company, branch, employee, ct);

    // TimeTracking holds the shared personnel lock. Issue one narrowly scoped
    // authorization per project check or reception, never an HR read port to Projects.
    private sealed record Permission(Guid Tenant, Guid Company, Guid Branch, Guid Actor, Guid Period);
    private Permission? permission;

    public async Task<bool> Matches(Guid tenant, Guid company, Guid branch, Guid employee, Guid user, Guid membership,
        Guid? projectPeriod, CancellationToken ct)
    {
        permission = null;
        if (!await binding.Matches(tenant, company, user, membership, ct) ||
            !await accounts.IsEnabled(actor.UserId, user, ct) ||
            !await workplace.Matches(tenant, company, branch, employee, membership, ct)) return false;
        if (projectPeriod is Guid id)
        {
            if (id == Guid.Empty || await Branch(tenant, company, ct) != branch) return false;
            permission = new(tenant, company, branch, actor.UserId, id);
        }
        return true;
    }

    bool IProjectPeriodScope.Take(Guid tenant, Guid company, Guid branch, Guid user, Guid period) =>
        Interlocked.Exchange(ref permission, null) == new Permission(tenant, company, branch, user, period);
}
