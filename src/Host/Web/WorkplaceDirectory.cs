using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class WorkplaceDirectory(IPersonalMembership membership, IAccountRegistry accounts, RequestActor actor)
    : IWorkplaceDirectory
{
    public async Task<Workplace> Read(Guid tenant, Guid company, bool includeAccounts, CancellationToken ct)
    {
        var scope = await membership.Workplace(tenant, company, includeAccounts, ct);
        var branches = scope.Departments.ToDictionary(d => d.Id, d => d.BranchId);
        StaffAccount[] people = [];
        if (includeAccounts)
        {
            var names = await accounts.ActiveNames(actor.UserId, scope.Members.Select(m => m.UserId).ToArray(), ct);
            people = scope.Members.Where(m => names.ContainsKey(m.UserId))
                .Select(m => new StaffAccount(m.MembershipId, names[m.UserId]))
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.MembershipId).ToArray();
        }
        return new(scope.Branches.Select(b => new StaffBranch(b.Id, b.Code, b.Name)).ToArray(),
            scope.Teams.Select(t => new StaffTeam(t.Id, t.Name,
                t.DepartmentId is Guid department ? branches[department] : null)).ToArray(), people);
    }
}
