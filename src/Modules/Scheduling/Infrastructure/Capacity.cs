using System.Text.Json;
using CraftOS.Scheduling.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class AppointmentCalendar
{
    private sealed record Assigned(WorkResources Requirements, Dictionary<Guid, Guid> Owners);
    private sealed record Occupied(Appointment Row, Allocation? Booking);
    private static Assigned Details(Allocation entry) =>
        JsonSerializer.Deserialize<Assigned>(entry.Content) ?? throw Invalid();

    private async Task<Occupied[]> Occupancy(CalendarScope scope, DateTime start, DateTime end,
        Guid? except, CancellationToken ct)
    {
        var rows = await Current(scope).Where(r => !r.Cancelled && r.Id != except &&
            r.EmployeeId != null && r.StartUtc < end && start < r.EndUtc).ToArrayAsync(ct);
        if (rows.Length == 0) return [];
        var ids = rows.Select(r => r.Id).ToArray();
        var allocations = await db.Set<Allocation>().AsNoTracking()
            .Where(a => a.TenantId == scope.Tenant && a.CompanyId == scope.Company && ids.Contains(a.AppointmentId))
            .ToDictionaryAsync(a => (a.AppointmentId, a.Revision), ct);
        return rows.Select(r => new Occupied(r, allocations.GetValueOrDefault((r.Id, r.Revision)))).ToArray();
    }

    private static HashSet<Guid> BusyPeople(IEnumerable<Occupied> active) =>
        active.SelectMany(r => r.Booking?.Members ?? [r.Row.EmployeeId!.Value]).ToHashSet();

    private async Task<Dictionary<Guid, int>> Peaks(CalendarScope scope, IEnumerable<Guid> requested, DateTime start,
        DateTime end, Guid? except, CancellationToken ct)
    {
        var ids = requested.ToArray();
        if (ids.Length == 0) return [];
        var all = db.Set<ResourceUse>().AsNoTracking()
            .Where(r => r.TenantId == scope.Tenant && ids.Contains(r.ResourceId));
        var active = await all.Where(r => !r.Cancelled && r.StartUtc < end && start < r.EndUtc &&
                !(r.AppointmentId == except && r.CompanyId == scope.Company) &&
                !all.Any(v => v.ResourceId == r.ResourceId && v.AppointmentId == r.AppointmentId &&
                    v.CompanyId == r.CompanyId && v.Revision > r.Revision))
            .Select(r => new { r.ResourceId, r.StartUtc, r.EndUtc, r.Quantity }).ToArrayAsync(ct);
        return active.GroupBy(r => r.ResourceId).ToDictionary(g => g.Key, g =>
            ResourceRules.Peak(start, end, g.Select(r => (r.StartUtc, r.EndUtc, r.Quantity))));
    }

    public Task<ResourcePage> Capacity(Guid tenant, Guid company, DateOnly? day, string? at, int? minutes,
        CancellationToken ct) =>
        Scope(tenant, company, false, async scope =>
        {
            var catalog = await Catalog(scope, ct);
            var today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, CalendarRules.Berlin);
            var window = new WorkWindow(day ?? DateOnly.FromDateTime(today), at ?? "09:00", minutes ?? 60);
            var (start, end) = ResourceRules.Bounds(window);
            var peaks = await Peaks(scope, catalog.Keys, start, end, null, ct);
            var active = await Occupancy(scope, start, end, null, ct);
            var busy = BusyPeople(active);
            var status = await Availability(scope, active, ct, (start, end));
            busy.UnionWith(status.Busy);
            var review = await Review(scope, active, ct);
            var companies = scope.Access.Companies.ToDictionary(c => c.Id);
            var resources = catalog.Values.Select(r =>
            {
                var used = peaks.GetValueOrDefault(r.Id);
                return new ResourceLine(r.Id, r.Revision, companies[r.CompanyId], r.Name, r.Kind, r.Capacity,
                    used, r.Capacity - used, r.CompanyId == scope.Company && scope.Resources!.CanManage
                        ? r.SharedWith.Where(companies.ContainsKey).ToArray() : []);
            }).ToArray();
            var teams = scope.Roster.Teams.Select(t => new CalendarLabel(t.Id, t.Name)).ToArray();
            var jobs = active.Where(r => r.Booking is not null && scope.CanRead(r.Row) && !scope.Hidden(r.Row))
                .OrderBy(x => x.Row.StartUtc).ThenBy(x => x.Row.Id).Select(x =>
                {
                    var r = x.Row;
                    var work = Details(x.Booking!).Requirements;
                    var items = work.Items!.Select(item => catalog.TryGetValue(item.ResourceId, out var resource)
                        ? $"{item.Quantity} × {resource.Name}" : "Freigabe entzogen").ToArray();
                    return new ResourceReservation(r.Id, Plan(r).Title!, r.StartUtc, r.EndUtc,
                        scope.People[r.EmployeeId!.Value].Name, teams.SingleOrDefault(t => t.Id == work.TeamId)?.Name, items)
                    {
                        DutyType = work.DutyType,
                        QualificationReview = review.Contains(r.Id),
                        AvailabilityReview = status.Review.Contains(r.Id)
                    };
                }).ToArray();
            return new ResourcePage(window,
                scope.Roster.Branches.Select(b => new CalendarLabel(b.Id, b.Name)).ToArray(), teams,
                scope.Roster.People.Where(p => p.Active).Select(p => new AvailableWorker(
                    p.Id, p.Name, p.Number, p.Job, p.TeamId, !busy.Contains(p.Id))).ToArray(), resources, jobs)
            {
                QualificationTypes = scope.CanSelectQualification ? await Choices(scope, ct) : null,
                // A branch roster cannot establish company-wide coverage, even on an empty day.
                DutyGaps = scope.CentralDispatch && jobs.Length == active.Count(r => r.Booking is not null)
                    ? ResourceRules.Uncovered(start, end, jobs) with { Uncertain = status.UncertainDuties } : null
            };
        }, ct);

    private async Task<CalendarEntry[]> TeamBlocks(CalendarScope scope, DateTime start, DateTime end,
        CancellationToken ct)
    {
        var all = await (from r in Current(scope)
                         join a in db.Set<Allocation>().AsNoTracking()
                             on new { r.TenantId, r.CompanyId, AppointmentId = r.Id, r.Revision }
                             equals new { a.TenantId, a.CompanyId, a.AppointmentId, a.Revision }
                         where !r.Cancelled && r.StartUtc < end && start < r.EndUtc
                         select new { r.EmployeeId, r.StartUtc, r.EndUtc, a.Members }).ToArrayAsync(ct);
        return all.SelectMany(r => r.Members.Where(id => r.EmployeeId != id && scope.People.ContainsKey(id))
            .Select(id => new CalendarEntry(null, null, r.StartUtc, r.EndUtc, id, null, null, null, null, null,
                null, false, false, null))).ToArray();
    }
}
