using CraftOS.Projects.Contracts.V1;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Purchasing;

public sealed class PurchaseSources(IProjectWork projects)
{
    public async Task<AvailableProjects> Browse(Guid tenant, Guid company, string? term, Guid? after, CancellationToken ct)
    {
        var page = await projects.Browse(tenant, false, company, term, after, ct);
        return new(page.Items.Where(p => p.CompanyId == company && !p.Completed && !p.Archived)
            .Select(p => new DemandProject(p.CustomerId, p.Id, p.Number, p.Name)).ToArray(), page.Next);
    }

    public async Task<MaterialPlan> Plan(Guid tenant, Guid company, Guid customerId, Guid projectId, CancellationToken ct)
    {
        var file = await projects.ReadFile(tenant, customerId, projectId, null, ct);
        var project = file.Project;
        if (project.CompanyId != company || project.CustomerId != customerId || project.Id != projectId || file.Partial)
            throw Missing();
        if (file.Closed) throw Conflict();
        var active = file.Packages.Where(p => !p.Done).Select(p => p.Id).ToHashSet();
        var materials = file.Values.Where(v => active.Contains(v.PackageId) && v.Stage == "plan" &&
                v.Metric == "material" && v.Material != null && v.Amount != "0")
            .Select(v => new PlanMaterial(v.Id, v.Material!, v.Amount, v.Unit, v.Source)).ToArray();
        return new(new DemandProject(customerId, projectId, project.Number, project.Name), file.Revision, materials);
    }
}
