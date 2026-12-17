using CraftOS.Communication.Contracts.V1;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class TaskDirectory(IPersonalMembership membership, IAccountRegistry accounts, RequestActor actor)
    : ITaskDirectory
{
    public async Task<TaskMember[]> Available(Guid tenantId, Guid? companyId, CancellationToken ct)
    {
        var staff = companyId is Guid company
            ? await membership.MembersOfCompany(tenantId, company, ct)
            : await membership.MembersForAssignment(tenantId, ct);
        var names = await accounts.ActiveNames(actor.UserId, staff.Select(m => m.UserId).ToArray(), ct);
        return staff.Where(m => names.ContainsKey(m.UserId))
            .Select(m => new TaskMember(new(m.UserId, names[m.UserId]), m.MembershipId))
            .OrderBy(m => m.Person.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
