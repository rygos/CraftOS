using System.Data;
using System.Globalization;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Postgres;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Projects;

public sealed class ProjectPeriods(ProjectsDbContext db, ITenantGate gate, IProjectPeriodScope access,
    IActiveProjectSites sites) : IProjectPeriods
{
    public Task Check(Guid tenant, Guid company, Guid branch, ProjectPeriod period, CancellationToken ct) =>
        WithAccess(tenant, company, branch, period, (_, _) => Task.FromResult(true), ct);

    public Task<ProjectPeriodReceipt> Receive(Guid tenant, Guid company, Guid branch, ProjectPeriod period,
        CancellationToken ct) =>
        WithAccess(tenant, company, branch, period, async (actor, lines) =>
        {
            var position = new InboxPosition(tenant, company, period.SeriesId, period.Id, period.Version,
                period.PreviousId, InboxPosition.Bind(period.SeriesId, period.Month));
            var (replay, current) = await position.Accept(db, branch, ct);
            await access.CheckSession(ct);
            if (replay)
            {
                var existing = await db.Set<ReceivedProjectPeriod>().AsNoTracking().Where(p =>
                    p.TenantId == tenant && p.CompanyId == company && p.BranchId == branch && p.PeriodId == period.Id)
                    .Select(p => new { p.ReceiptId, p.ReceivedAt, p.Month, p.Lines })
                    .SingleOrDefaultAsync(ct) ?? throw Conflict();
                if (existing.Month != period.Month ||
                    !JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(existing.Lines),
                        JsonSerializer.SerializeToElement(lines))) throw Conflict();
                return new ProjectPeriodReceipt(existing.ReceiptId, period.Id, existing.ReceivedAt, current);
            }

            var received = await db.Database.SqlQueryRaw<DateTime>("SELECT clock_timestamp() AS \"Value\"").SingleAsync(ct);
            var id = Guid.CreateVersion7();
            db.Add(new ReceivedProjectPeriod(tenant, company, branch, period.Id, id, received, actor.UserId,
                actor.MembershipId, period.Month, JsonSerializer.Serialize(lines)));
            await db.SaveChangesAsync(ct);
            return new ProjectPeriodReceipt(id, period.Id, received, true);
        }, ct);

    private Task<T> WithAccess<T>(Guid tenant, Guid company, Guid branch, ProjectPeriod period,
        Func<ModuleActor, ProjectPeriodLine[], Task<T>> action, CancellationToken ct) =>
        sites.WithSites(tenant, company, (scope, requireActive) =>
            db.RunScoped(gate, tenant, "projects.period_receive", actor =>
                actor.UserId == scope.ActorId && actor.MembershipId == scope.MembershipId &&
                actor.Can("projects.periods.receive") && actor.Can("projects.time.read") &&
                actor.Companies.Any(c => c.Id == company), async actor =>
            {
                // The caller holds the shared personnel lock through this independent commit.
                if (branch == Guid.Empty || !access.Take(tenant, company, branch, actor.UserId, period.Id))
                    throw Forbidden();
                var lines = Validate(period);
                await VerifyProjects(tenant, company, lines, scope, requireActive, ct);
                await access.CheckSession(ct);
                var result = await action(actor, lines);
                await access.CheckSession(ct);
                return result;
            }, ct, IsolationLevel.ReadCommitted), ct);

    internal static ProjectPeriodLine[] Validate(ProjectPeriod period)
    {
        if (period.Lines is null || !DateOnly.TryParseExact(period.Month + "-01", "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var first)) throw Conflict();
        var lines = period.Lines.ToArray();
        var ids = new HashSet<Guid>();
        var remaining = (DateTime.DaysInMonth(first.Year, first.Month) * 24L + 1) * TimeSpan.TicksPerHour;
        foreach (var line in lines)
        {
            if (line is null || line.AllocationId == Guid.Empty || !ids.Add(line.AllocationId) ||
                line.ProjectId == Guid.Empty || line.OrderId == Guid.Empty || line.TaskId == Guid.Empty ||
                line.ProjectRevision <= 0 || line.Ticks <= 0 || line.Ticks > remaining) throw Conflict();
            remaining -= line.Ticks;
        }
        return lines;
    }

    // Verify the exact journal revision and today's access, including on replay.
    // A later completion never changes the assigned duration or the frozen revision.
    private async Task VerifyProjects(Guid tenant, Guid company, ProjectPeriodLine[] lines, CustomerScope scope,
        Func<Guid, Guid[], Task> requireActive, CancellationToken ct)
    {
        // A queued personnel writer and a queued plan writer can otherwise strand
        // readers on separate connections. The outer caller can reopen the full scope.
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('lock_timeout', '1500ms', true)
             WHERE current_setting('lock_timeout')::interval NOT BETWEEN interval '1 ms' AND interval '1500 ms';
            SELECT set_config('craftos.companies', {company.ToString()}, true),
                   set_config('craftos.projects', 'directory', true)
            """, ct);
        IQueryable<ProjectRevision> Journal(Guid project, Guid customer) =>
            db.Set<ProjectRevision>().AsNoTracking().Where(p => p.TenantId == tenant && p.CompanyId == company &&
                p.CustomerId == customer && p.ProjectId == project);

        // First resolve immutable history only. Acquire CRM customer/site locks in
        // a stable order before the shared plan locks, as in project maintenance.
        var customers = new SortedDictionary<Guid, HashSet<Guid>>();
        var plans = new List<Plan>();
        foreach (var group in lines.GroupBy(l => l.ProjectId).OrderBy(g => g.Key))
        {
            var customer = await db.Set<RegisteredProject>().AsNoTracking()
                .Where(p => p.TenantId == tenant && p.CompanyId == company && p.Id == group.Key)
                .Select(p => (Guid?)p.CustomerId).SingleOrDefaultAsync(ct) ?? throw Missing();
            var state = new WorkState();
            var expected = group.ToLookup(l => l.ProjectRevision);
            var last = group.Max(l => l.ProjectRevision);
            var records = Journal(group.Key, customer).Where(p => p.Revision <= last).OrderBy(p => p.Revision);
            var bound = new List<(ProjectPeriodLine Line, Guid Site)>();
            await foreach (var row in records.AsAsyncEnumerable().WithCancellation(ct))
            {
                state.Apply(row);
                foreach (var line in expected[row.Revision])
                {
                    var site = Site(state, line, true);
                    bound.Add((line, site.Id));
                    if (!customers.TryGetValue(customer, out var active)) customers.Add(customer, active = []);
                    active.Add(site.Id);
                }
            }
            if (bound.Count != group.Count()) throw Missing();
            plans.Add(new(group.Key, customer, state, bound));
        }
        foreach (var (customer, active) in customers) await requireActive(customer, active.ToArray());

        // Re-read the tail at READ COMMITTED after waiting. A concurrent change
        // to readers must take effect even if this delivery already has a receipt.
        foreach (var plan in plans)
        {
            var key = $"{tenant:N}/{plan.Project:N}";
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.project_plan'), hashtext({key}))", ct);
            var last = plan.State.Revision;
            var tail = Journal(plan.Project, plan.Customer).Where(p => p.Revision > last).OrderBy(p => p.Revision);
            await foreach (var row in tail.AsAsyncEnumerable().WithCancellation(ct)) plan.State.Apply(row);
            foreach (var (line, id) in plan.Assignments)
            {
                var current = Site(plan.State, line, false);
                if (current.Id != id || !current.Visible(scope)) throw Missing();
            }
        }
    }

    private sealed record Plan(Guid Project, Guid Customer, WorkState State,
        List<(ProjectPeriodLine Line, Guid Site)> Assignments);

    internal static AssignedSite Site(WorkState state, ProjectPeriodLine line, bool atAssignment)
    {
        if (!state.Tasks.TryGetValue(line.TaskId, out var task) || task.Kind != "task" ||
            !state.Packages.TryGetValue(task.PackageId, out var package) || package.OrderId != line.OrderId ||
            !state.Orders.ContainsKey(line.OrderId) || !state.Sites.TryGetValue(package.SiteId, out var site) ||
            atAssignment && (state.Closure is not null || package.Done || task.Done)) throw Missing();
        return site;
    }
}
