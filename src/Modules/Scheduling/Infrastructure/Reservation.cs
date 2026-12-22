using System.Text.Json;
using CraftOS.Scheduling.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class AppointmentCalendar
{
    private sealed record Decision(Assigned Assignment, Guid[] Members, string Weather, string? Reason);

    private async Task<string> Forecast(CalendarScope scope, WeatherCriteria? criteria, Guid? branch,
        DateTime start, DateTime end, CancellationToken ct)
    {
        if (criteria is null) return "independent";
        if (!branch.HasValue) throw Invalid();
        var report = await db.Set<WeatherReport>().AsNoTracking()
            .Where(s => s.TenantId == scope.Tenant && s.CompanyId == scope.Company && s.BranchId == branch &&
                s.StartUtc <= start && s.EndUtc >= end)
            .OrderByDescending(s => s.IssuedUtc).ThenByDescending(s => s.OccurredAt).FirstOrDefaultAsync(ct);
        return ResourceRules.Weather(criteria, report is null ? null : new WeatherSample(report.BranchId, null,
            report.IssuedUtc, report.Rain, report.Wind, report.Temperature), DateTime.UtcNow);
    }

    private async Task<Decision> Assess(CalendarScope scope, WorkRequest? work, DateTime start, DateTime end,
        Guid? except, Dictionary<Guid, ResourcePool> resources, CancellationToken ct, bool selecting = false)
    {
        if (work?.Requirements is not { } needs) throw Invalid();
        ResourceRules.Validate(needs);
        if (selecting && needs.RequiredQualificationId.HasValue && !scope.CanSelectQualification) throw Forbidden();
        if (!scope.People.TryGetValue(work.EmployeeId, out var lead) || !lead.Active ||
            work.BranchId.HasValue && !scope.Roster.Branches.Any(b => b.Id == work.BranchId)) throw Invalid();
        var crew = new[] { lead.Id };
        if (needs.TeamId is Guid team)
        {
            if (!scope.Roster.Teams.Any(t => t.Id == team) || lead.TeamId != team) throw Invalid();
            crew = scope.Roster.People.Where(p => p.Active && p.TeamId == team).Select(p => p.Id).Order().ToArray();
        }
        var owners = new Dictionary<Guid, Guid>();
        foreach (var item in needs.Items!)
        {
            if (!resources.TryGetValue(item.ResourceId, out var pool)) throw Missing();
            owners.Add(pool.Id, pool.CompanyId);
        }

        var weather = await Forecast(scope, needs.Weather, work.BranchId, start, end, ct);
        var busy = BusyPeople(await Occupancy(scope, start, end, except, ct));
        var peak = await Peaks(scope, owners.Keys, start, end, except, ct);
        var reason = needs.RequiredJob is string job && !string.Equals(job, lead.Job, StringComparison.OrdinalIgnoreCase)
            ? "job" :
            needs.RequiredQualificationId is Guid required &&
                ((selecting && !(await Choices(scope, ct)).Any(k => k.Id == required)) ||
                 !await qualifications.Covers(scope.Tenant, scope.Company, lead.Id, required, start, end, ct))
                ? "qualification" :
            crew.Any(busy.Contains) || await Unavailable(scope, crew, start, end, ct) ? "person" :
            needs.Items.Any(item => peak.GetValueOrDefault(item.ResourceId) + item.Quantity >
                resources[item.ResourceId].Capacity) ? "capacity" :
            weather is "unknown" or "unsuitable" ? "weather" : null;
        return new Decision(new(needs, owners), crew, weather, reason);
    }

    public Task<ProposalPage> Preview(Guid tenant, Guid company, PreviewWork input, CancellationToken ct) =>
        Scope(tenant, company, false, async scope =>
        {
            var catalog = await Catalog(scope, ct);
            var results = new List<Proposal>();
            foreach (var window in ResourceRules.Candidates(input))
            {
                var (start, end) = ResourceRules.Bounds(window);
                var result = await Assess(scope, input.Work, start, end, null, catalog, ct, selecting: true);
                results.Add(new(window, result.Weather, result.Reason));
            }
            return new ProposalPage(results.Where(p => p.Conflict is null).ToArray(),
                results.Where(p => p.Conflict is not null).ToArray());
        }, ct);

    public Task<CalendarEntry> Reserve(Guid tenant, Guid company, ReserveWork input, CancellationToken ct) =>
        Scope(tenant, company, true, async scope =>
        {
            if (scope.Resources?.CanBook != true) throw Forbidden();
            if (input.RequestId == Guid.Empty || input.Window is not { } window ||
                input.Work is not { Requirements: { } needs } work) throw Invalid();
            var plan = CalendarRules.Validate(new(input.Title, window.Day, window.At, "Europe/Berlin",
                window.Minutes, work.BranchId, work.EmployeeId, false, "planned", null), true);
            Authorize(scope, plan);
            ResourceRules.Validate(needs);
            if (needs.RequiredQualificationId.HasValue && !scope.CanSelectQualification) throw Forbidden();
            var first = await Versions(scope).SingleOrDefaultAsync(
                r => r.SeriesId == input.RequestId && r.Revision == 1 && r.Position == 1, ct);
            if (first is not null)
            {
                if (first.ActorId != scope.User || Plan(first) != plan) throw Conflict();
                var stored = await AllocationFor(scope, first.Id, first.Revision, ct);
                if (stored is null || JsonSerializer.Serialize(Details(stored).Requirements) !=
                    JsonSerializer.Serialize(needs)) throw Conflict();
                var current = await Current(scope).SingleAsync(r => r.Id == first.Id, ct);
                if (!scope.CanRead(current)) throw Missing();
                return (await Entries(scope, [current], ct)).Single();
            }

            var row = Build(scope, plan, input.RequestId, 1, 1, 1);
            var result = await Append(scope, row, plan, null, null, ct, needs);
            await db.SaveChangesAsync(ct);
            return result;
        }, ct);

    private Task<Allocation?> AllocationFor(CalendarScope scope, Guid id, long revision, CancellationToken ct) =>
        db.Set<Allocation>().AsNoTracking().SingleOrDefaultAsync(r =>
            r.TenantId == scope.Tenant && r.CompanyId == scope.Company && r.AppointmentId == id &&
            r.Revision == revision, ct);

    private async Task<bool> Allocate(CalendarScope scope, Appointment row, AppointmentPlan plan,
        WorkResources? requirements, CancellationToken ct)
    {
        var previous = row.Revision == 1 ? null : await AllocationFor(scope, row.Id, row.Revision - 1, ct);
        if (previous is null && requirements is null)
        {
            if (!row.Cancelled && row.EmployeeId is Guid person &&
                (BusyPeople(await Occupancy(scope, row.StartUtc, row.EndUtc, row.Id, ct)).Contains(person) ||
                 !plan.Private && await Unavailable(scope, [person], row.StartUtc, row.EndUtc, ct))) throw Conflict();
            return false;
        }
        if (scope.Resources?.CanBook != true) throw Forbidden();
        if (plan.EmployeeId is not Guid lead || plan.Private) throw Invalid();
        Guid[] members;
        Assigned assignment;
        if (row.Cancelled)
        {
            if (previous is null) throw Invalid();
            assignment = Details(previous);
            members = previous.Members;
        }
        else
        {
            var needs = requirements ?? Details(previous!).Requirements;
            var decision = await Assess(scope, new(lead, plan.BranchId, needs), row.StartUtc, row.EndUtc, row.Id,
                await Catalog(scope, ct), ct, selecting: requirements is not null);
            if (decision.Reason is not null || needs.TeamId.HasValue && previous is not null &&
                !decision.Members.SequenceEqual(previous.Members)) throw Conflict();
            assignment = decision.Assignment;
            members = decision.Members;
        }

        db.Add(new Allocation(row.TenantId, row.CompanyId, row.Id, row.Revision, members,
            JsonSerializer.Serialize(assignment), row.ActorId, row.OccurredAt));
        foreach (var item in assignment.Requirements.Items!)
            db.Add(new ResourceUse(row.TenantId, row.CompanyId, row.Id, row.Revision, item.ResourceId,
                assignment.Owners[item.ResourceId], row.StartUtc, row.EndUtc, item.Quantity, row.Cancelled,
                row.ActorId, row.OccurredAt));
        return true;
    }
}
