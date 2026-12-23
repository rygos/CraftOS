using CraftOS.Context;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Payroll.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using CraftOS.TimeTracking.Contracts.V1;

namespace CraftOS.Host;

internal sealed partial class PeriodRecipients(IPayrollPeriods payroll, IProjectPeriods projects, ILoggerFactory logs)
    : IPeriodRecipients
{
    public void ReportInvalidProjection() => InvalidProjection(logs.CreateLogger("CraftOS.Host.Requests"));

    [LoggerMessage(EventId = 1302, Level = LogLevel.Warning,
        Message = "An invalid period delivery was isolated. Verify stored projections before retrying.")]
    private static partial void InvalidProjection(ILogger logger);

    public async Task<InternalReceipt> Payroll(Guid tenant, Guid company, Guid branch, ReleasedPayroll input,
        CancellationToken ct)
    {
        var r = input.Reference;
        var receipt = await payroll.Receive(tenant, company, branch, new(r.Id, r.SeriesId, r.Month, r.Version,
            r.PreviousId, input.EmployeeId, input.Work, input.Travel, input.Break, input.Gaps), ct);
        return new(receipt.Id, receipt.PeriodId, receipt.ReceivedAt);
    }

    private static ProjectPeriod Map(ReleasedProjects input)
    {
        var r = input.Reference;
        return new(r.Id, r.SeriesId, r.Month, r.Version, r.PreviousId,
            input.Lines.Select(l => new ProjectPeriodLine(l.AllocationId, l.ProjectId, l.ProjectRevision,
                l.OrderId, l.TaskId, l.Billable, l.Ticks)).ToArray());
    }

    public async Task<InternalReceipt> Projects(Guid tenant, Guid company, Guid branch, ReleasedProjects input,
        CancellationToken ct)
    {
        var receipt = await projects.Receive(tenant, company, branch, Map(input), ct);
        return new(receipt.Id, receipt.PeriodId, receipt.ReceivedAt);
    }

    public async Task<bool> ProjectsVisible(Guid tenant, Guid company, Guid branch, ReleasedProjects input,
        CancellationToken ct)
    {
        try
        {
            await projects.Check(tenant, company, branch, Map(input), ct);
            return true;
        }
        catch (CustomerException e) when (e.Error is CustomerError.NotFound or CustomerError.Forbidden)
        {
            return false;
        }
        catch (ModuleException e) when (e.Failure is Failure.NotFound or Failure.Forbidden)
        {
            return false;
        }
    }
}
