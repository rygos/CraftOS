using CraftOS.Identity.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class ProjectSources(IPublicationDirectory companies, IPersonalMembership membership,
    IAccountRegistry accounts, RequestActor actor) : IProjectSources
{
    public async Task<ProjectMember[]> Team(Guid tenant, Guid company, CancellationToken ct)
    {
        var staff = await membership.MembersOfCompany(tenant, company, ct);
        var names = await accounts.ActiveNames(actor.UserId, staff.Select(m => m.UserId).ToArray(), ct);
        return staff.Where(m => names.ContainsKey(m.UserId))
            .Select(m => new ProjectMember(new(m.UserId, names[m.UserId]), m.MembershipId))
            .OrderBy(m => m.Person.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task<bool> CustomNumbers(Guid tenant, Guid company, CancellationToken ct) =>
        (await companies.Publication(tenant, company, null, ct)).Enabled;
}
