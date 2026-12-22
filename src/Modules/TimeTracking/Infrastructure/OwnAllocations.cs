using CraftOS.Context;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

public sealed class OwnAllocations(TimeTrackingDbContext db, OwnTimesheets sheets, ITenantGate gate,
    ITimeProjects projects) : IOwnAllocations
{
    private static void CheckIds(params Guid[] ids)
    {
        if (ids.Contains(Guid.Empty)) throw Invalid();
    }

    private IQueryable<Allocation> Own(TimesheetKey key) =>
        db.Set<Allocation>().AsNoTracking().Where(a => a.TenantId == key.TenantId &&
            a.CompanyId == key.CompanyId && a.EmployeeId == key.EmployeeId);

    private async Task<VersionedShift> Open(TimesheetKey key, bool write, CancellationToken ct)
    {
        var shift = await db.CurrentShift(key, ct);
        var operation = write ? "time_tracking.allocate" : "time_tracking.allocations";
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.timesheet_id', {key.Id.ToString()}, true),
                   set_config('craftos.operation', {operation}, true)
            """, ct);
        return shift;
    }

    public Task<ActivityChoices> Choices(Guid tenant, Guid company, Guid sheet, Guid customer, Guid project,
        CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (employee, actor) =>
        {
            if (!AllocationRules.Allowed(actor, true)) throw Forbidden();
            CheckIds(sheet, customer, project);
            if (await db.ReadAsync(new(tenant, company, employee, sheet), ct) is null) throw Missing();
            return await projects.WithProject(tenant, company, customer, project, plan =>
                Task.FromResult(new ActivityChoices(plan.Revision,
                    plan.Activities.Where(a => a.Open).Select(a => a.Choice)
                        .OrderBy(a => a.Title, StringComparer.Ordinal).ThenBy(a => a.TaskId).ToArray())), ct);
        }, ct, allocation: true);

    public Task<AllocationResult> Allocate(Guid tenant, Guid company, Guid sheet, AllocateTime input,
        CancellationToken ct) =>
        gate.WithActor(tenant, actor =>
        {
            CheckIds(tenant, company, sheet);
            if (!OwnTimeRules.Allowed(actor, company, true) || !AllocationRules.Allowed(actor, true)) throw Forbidden();
            var (start, end) = AllocationRules.Validate(input);
            // Acquire the source before the time transaction so its locks outlive the insert.
            return projects.WithProject(tenant, company, input.CustomerId, input.ProjectId, plan =>
                sheets.Scope(tenant, company, true, async (employee, current) =>
                {
                    var key = new TimesheetKey(tenant, company, employee, sheet);
                    var shift = (await Open(key, true, ct)).Effective;
                    var activity = plan.Activities.SingleOrDefault(a => a.Choice.TaskId == input.TaskId) ?? throw Missing();
                    var choice = activity.Choice;
                    var own = Own(key);
                    var previous = await own.Where(a => a.RequestId == input.RequestId)
                        .Select(a => new { a.Id, a.TimesheetId, a.StartUtcTicks, a.EndUtcTicks, a.Billable,
                            a.CustomerId, a.ProjectId, a.ProjectRevision, a.TaskId }).SingleOrDefaultAsync(ct);
                    if (previous is not null)
                    {
                        if (previous.TimesheetId != sheet || previous.StartUtcTicks != start ||
                            previous.EndUtcTicks != end || previous.Billable != input.Billable ||
                            previous.CustomerId != plan.CustomerId || previous.ProjectId != plan.Id ||
                            previous.ProjectRevision != input.ProjectRevision || previous.TaskId != choice.TaskId)
                            throw Conflict();
                        return new AllocationResult(new(previous.Id, sheet), false);
                    }

                    if (!activity.Open || input.ProjectRevision != plan.Revision ||
                        !AllocationRules.Covered(shift, start, end) ||
                        await own.AnyAsync(a => a.StartUtcTicks < end && a.EndUtcTicks > start, ct)) throw Conflict();
                    var id = Guid.CreateVersion7();
                    db.Add(new Allocation(tenant, company, employee, id, sheet, input.RequestId, start, end,
                        input.Billable, plan.CustomerId, plan.Id, plan.Revision, choice.OrderId, choice.SiteId,
                        choice.PackageId, choice.TaskId, current.UserId, current.MembershipId, DateTime.UtcNow));
                    await db.SaveChangesAsync(ct);
                    await db.Invalidate(key, null, ct);
                    await db.InvalidatePeriods(key, start, end, ct);
                    return new AllocationResult(new(id, sheet), true);
                }, ct, allocation: true), ct);
        }, ct);

    public Task<OwnAllocationPage> Allocations(Guid tenant, Guid company, Guid sheet, CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (employee, actor) =>
        {
            CheckIds(sheet);
            var key = new TimesheetKey(tenant, company, employee, sheet);
            var state = await Open(key, false, ct);
            var stored = await Own(key).Where(a => a.TimesheetId == sheet)
                .Select(a => new { a.Id, a.CustomerId, a.ProjectId, a.ProjectRevision, a.TaskId, a.OrderId,
                    a.PackageId, a.SiteId, a.StartUtcTicks, a.EndUtcTicks, a.Billable }).ToArrayAsync(ct);
            // No person lock across a project read: writers lock the project first.
            // Detect any intervening approval across the two read-committed queries.
            await db.Database.ExecuteSqlRawAsync("SELECT set_config('craftos.operation', 'time_tracking.read', true)", ct);
            if (await db.Set<CorrectionDecision>().LongCountAsync(d => d.TenantId == tenant && d.CompanyId == company &&
                d.EmployeeId == employee && d.TimesheetId == sheet && d.Approved, ct) != state.Version) throw Conflict();
            var visible = new List<AllocatedTime>();
            foreach (var group in stored.GroupBy(a => (a.CustomerId, a.ProjectId)))
            {
                try
                {
                    var project = await projects.WithProject(tenant, company, group.Key.CustomerId, group.Key.ProjectId,
                        Task.FromResult, ct);
                    var activities = project.Activities.ToDictionary(a => a.Choice.TaskId, a => a.Choice);
                    foreach (var row in group)
                    {
                        if (!activities.TryGetValue(row.TaskId, out var task) || task.SiteId != row.SiteId ||
                            task.OrderId != row.OrderId || task.PackageId != row.PackageId) continue;
                        visible.Add(new(row.Id, sheet, project.CustomerId, project.Id, project.Number, project.Name,
                            row.ProjectRevision, task, new(row.StartUtcTicks, DateTimeKind.Utc),
                            new(row.EndUtcTicks, DateTimeKind.Utc), row.Billable,
                            AllocationRules.Ticks(row.EndUtcTicks - row.StartUtcTicks)));
                    }
                }
                catch (ModuleException e) when (e.Failure == Failure.NotFound)
                {
                    // An inaccessible project contributes neither identifiers nor durations.
                }
            }
            return AllocationRules.Page(AllocationRules.Allowed(actor, true), state.Effective, visible);
        }, ct, allocation: true);
}
