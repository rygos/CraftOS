using System.Data;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.CRM.Contracts.V1;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using CraftOS.Scheduling.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class AppointmentCalendar(SchedulingDbContext db, ITenantGate gate, IPlanningRoster roster,
    IPlanningQualifications qualifications, IPlanningAvailability availability, ICustomers customers,
    IDedicatedCalendarSession calendarSession) : IAppointmentCalendar, IResourcePlanning
{
    private static bool MayOpen(ModuleActor a) => a.Can("scheduling.company.read") ||
        a.Can("scheduling.personal.read") || a.Can("scheduling.dispatch.read");

    private static CalendarAccess Rights(ModuleActor a) => new(
        a.Companies.Select(c => new CalendarLabel(c.Id, c.Name)).ToArray(), a.Can("scheduling.company.read"),
        a.Can("scheduling.company.read") && a.Can("scheduling.company.edit"),
        a.Can("scheduling.personal.read"), a.Can("scheduling.personal.read") && a.Can("scheduling.personal.edit"),
        a.Can("scheduling.dispatch.read"), a.Can("scheduling.dispatch.read") && a.Can("scheduling.dispatch.edit"),
        a.Can("scheduling.notify") && a.Can("crm.customers.read") && a.Can("crm.contacts.read"));

    public Task<CalendarAccess> Access(Guid tenant, CancellationToken ct) =>
        gate.WithActor(tenant, a => Task.FromResult(MayOpen(a) ? Rights(a) with
        {
            TestCalendars = CalendarProfile.Available(a)
        } : throw Forbidden()), ct);

    private sealed class CalendarScope(ModuleActor actor, Guid company, PlanningRoster workforce)
    {
        public Guid Tenant => actor.TenantId;
        public Guid Company => company;
        public Guid User => actor.UserId;
        public Guid Member => actor.MembershipId;
        public CalendarAccess Access { get; } = Rights(actor);
        public ResourceAccess? Resources { get; } = ResourcePermissions(actor);
        public bool CanSelectQualification => Resources is not null && actor.Can("scheduling.qualifications.select");
        public CalendarLabel[]? Choices { get; set; }
        public bool CentralDispatch => actor.Can("scheduling.dispatch.central");
        public PlanningRoster Roster => workforce;
        public Dictionary<Guid, PlanningPerson> People { get; } = workforce.People.ToDictionary(p => p.Id);

        public bool CanEdit(Guid? employeeId) => employeeId is Guid id
            ? People.TryGetValue(id, out var person) && (Access.EditDispatch || (person.Self && Access.EditPersonal))
            : Access.EditCompany;

        public bool CanRead(Appointment row) =>
            (row.EmployeeId is Guid id ? People.ContainsKey(id) : Access.Company) &&
            (Plan(row).BranchId is not Guid branch || Roster.Branches.Any(b => b.Id == branch));

        public bool Hidden(Appointment row) => row.PrivateMemberId is Guid owner &&
            (Member != owner || !People.TryGetValue(row.EmployeeId!.Value, out var person) || !person.Self);

        public CalendarEntry View(Appointment row, TestEnvelope? sent, bool allocated = false)
        {
            if (!CanRead(row)) throw Missing();
            if (Hidden(row))
                return new(null, null, row.StartUtc, row.EndUtc, row.EmployeeId, null, null, null, null, null,
                    null, false, false, null);
            var plan = Plan(row);
            var contact = plan.Channel is not null;
            return new(row.Id, row.Revision, row.StartUtc, row.EndUtc, row.EmployeeId,
                Access.Notify ? plan : plan with { Channel = null }, row.SeriesId, row.Position, row.Count,
                row.EveryWeeks, row.OriginalDay, !row.Cancelled && CanEdit(row.EmployeeId) &&
                (!contact || Access.Notify) && (!allocated || Resources?.CanBook == true), contact, sent is null ? null :
                new(sent.Kind, sent.Status, Access.Notify ? sent.Destination : null, Access.Notify ? sent.Message : null));
        }
    }

    private Task<T> Scope<T>(Guid tenant, Guid company, bool write, Func<CalendarScope, Task<T>> action,
        CancellationToken ct) =>
        db.RunScoped(gate, tenant, write ? "scheduling.edit" : "scheduling.read",
            a => MayOpen(a) && a.Companies.Any(c => c.Id == company),
            async a =>
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                if (write)
                {
                    var tenantKey = tenant.ToString("N");
                    var staffKey = $"{tenant:N}/{company:N}";
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.schedule'), hashtext({tenantKey}))", ct);
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.personnel'), hashtext({staffKey}))", ct);
                }
                var workforce = await roster.Read(tenant, company, ct);
                return await action(new(a, company, workforce));
            }, ct, write ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead);

    private IQueryable<Appointment> Versions(CalendarScope scope) =>
        db.Set<Appointment>().AsNoTracking().Where(r => r.TenantId == scope.Tenant && r.CompanyId == scope.Company);

    private IQueryable<Appointment> Current(CalendarScope scope)
    {
        var all = Versions(scope);
        return all.Where(r => !all.Any(v => v.Id == r.Id && v.Revision > r.Revision));
    }

    private static AppointmentPlan Plan(Appointment row) => JsonSerializer.Deserialize<AppointmentPlan>(row.Content)!;

    private async Task<CalendarEntry[]> Entries(CalendarScope scope, Appointment[] rows, CancellationToken ct,
        CalendarLabel[]? choices = null)
    {
        var visible = rows.Where(r => scope.CanRead(r) && !(r.Cancelled && scope.Hidden(r))).ToArray();
        var ids = visible.Where(r => !scope.Hidden(r)).Select(r => r.Id).ToArray();
        var sent = await db.Set<TestEnvelope>().AsNoTracking()
            .Where(s => s.TenantId == scope.Tenant && s.CompanyId == scope.Company && ids.Contains(s.AppointmentId))
            .ToDictionaryAsync(s => (s.AppointmentId, s.Revision), ct);
        var allocations = db.Set<Allocation>().AsNoTracking()
            .Where(a => a.TenantId == scope.Tenant && a.CompanyId == scope.Company && ids.Contains(a.AppointmentId));
        if (!scope.Access.Dispatch)
        {
            var allocated = await allocations.Select(a => a.AppointmentId).Distinct().ToHashSetAsync(ct);
            return visible.Select(r => scope.View(r, sent.GetValueOrDefault((r.Id, r.Revision)), allocated.Contains(r.Id)))
                .ToArray();
        }
        // Both reviews use the crew of the current, visible revision.
        var assigned = await (from a in allocations
                              join r in Current(scope) on new { Id = a.AppointmentId, a.Revision } equals new { r.Id, r.Revision }
                              select a).ToDictionaryAsync(a => a.AppointmentId, ct);
        var items = visible.Select(r => new Occupied(r, assigned.GetValueOrDefault(r.Id))).ToArray();
        var review = await Review(scope, items, ct);
        var status = await Availability(scope, items, ct);
        return items.Select(x =>
        {
            var r = x.Row;
            var entry = scope.View(r, sent.GetValueOrDefault((r.Id, r.Revision)), x.Booking is not null);
            if (review.Contains(r.Id)) entry = entry with { QualificationReview = true };
            if (status.Review.Contains(r.Id)) entry = entry with { AvailabilityReview = true };
            if (choices is null || x.Booking is null || !entry.CanEdit) return entry;
            var required = Details(x.Booking).Requirements.RequiredQualificationId;
            var current = choices.FirstOrDefault(k => k.Id == required);
            return entry with { Qualification = new(required.HasValue, current?.Id) };
        }).ToArray();
    }

    public Task<CalendarEntry> Read(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scope(tenant, company, false, async scope =>
        {
            var current = await Current(scope).SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw Missing();
            if (!scope.CanRead(current) || scope.Hidden(current)) throw Missing();
            return (await Entries(scope, [current], ct)).Single();
        }, ct);

    public Task<CalendarPage> List(Guid tenant, Guid company, DateOnly? from, int? days, CancellationToken ct) =>
        Scope(tenant, company, false, async scope =>
        {
            var day = from ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, CalendarRules.Berlin));
            var length = days ?? 28;
            if (length is < 1 or > 93 || day.Year is < 2000 or > 2199) throw Invalid();
            var start = CalendarRules.Start(day, "00:00", "Europe/Berlin");
            var end = TimeZoneInfo.ConvertTimeToUtc(day.AddDays(length).ToDateTime(TimeOnly.MinValue), CalendarRules.Berlin);
            var visible = scope.People.Keys.ToArray();
            var companyCalendar = scope.Access.Company;
            var rows = await Current(scope).Where(r => r.StartUtc < end && r.EndUtc > start &&
                    (r.EmployeeId == null ? companyCalendar : visible.Contains(r.EmployeeId.Value)))
                .OrderBy(r => r.StartUtc).ThenBy(r => r.Id).ToArrayAsync(ct);
            var choices = scope.CanSelectQualification && scope.Resources?.CanBook == true
                ? await Choices(scope, ct) : null;
            var listed = await Entries(scope, rows, ct, choices);
            var teamBlocks = await TeamBlocks(scope, start, end, ct);
            return new CalendarPage(day, length,
                scope.Roster.Branches.Select(b => new CalendarLabel(b.Id, b.Name)).ToArray(),
                scope.Roster.People.Select(p => new CalendarPerson(p.Id, p.Name, p.Number, p.BranchId, p.Active, p.Self,
                    scope.CanEdit(p.Id))).ToArray(), listed.Concat(teamBlocks).OrderBy(e => e.StartUtc).ToArray())
                { QualificationTypes = choices };
        }, ct);
}
