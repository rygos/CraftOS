using CraftOS.CRM.Contracts.V1;
using CraftOS.Context;
using CraftOS.Projects.Contracts.V1;
using CraftOS.TimeTracking.Contracts.V1;

namespace CraftOS.Host;

internal sealed class TimeProjects(IProjectActivities source) : ITimeProjects
{
    public async Task<T> WithProject<T>(Guid tenant, Guid company, Guid customer, Guid project,
        Func<TimeProject, Task<T>> action, CancellationToken ct)
    {
        try
        {
            return await source.WithPlan(tenant, company, customer, project, plan =>
            {
                var record = plan.Project;
                if (record.CompanyId != company || record.CustomerId != customer || record.Id != project)
                    throw ModuleException.Missing();
                var activities = plan.Activities.Select(t => new TimeActivity(
                    new(t.TaskId, t.Title, t.PackageId, t.Package, t.OrderId, t.OrderNumber, t.SiteId, t.Site),
                    t.Open)).ToArray();
                return action(new(customer, project, record.Number, record.Name, plan.Revision, activities));
            }, ct);
        }
        catch (CustomerException e) when (e.Error == CustomerError.NotFound)
        {
            throw ModuleException.Missing();
        }
    }
}
