using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Scheduling.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class MobileOrders
{
    internal static bool MayPreview(ModuleActor actor, Guid company) =>
        !actor.Owner && Allowed(actor, company, true);

    public Task<DispatchPreview> Preview(Guid tenant, Guid company, Guid appointment, DispatchSelection selection,
        CancellationToken ct) =>
        gate.WithActor(tenant, actor =>
        {
            if (!source.IsSession || !MayPreview(actor, company)) throw Forbidden();
            if (tenant == Guid.Empty || company == Guid.Empty || appointment == Guid.Empty ||
                selection.AllocationRevision < 1 || selection.ProjectRevision < 1 || selection.CustomerId == Guid.Empty ||
                selection.ProjectId == Guid.Empty || selection.TaskId == Guid.Empty) throw Invalid();

            return source.WithProject(tenant, company, selection.CustomerId, selection.ProjectId, true,
                (revision, tasks) => Scope(tenant, company, true, current =>
                    Candidates(current, company, appointment, selection, revision, tasks, ct), ct, preview: true), ct);
        }, ct);

    private async Task<DispatchPreview> Candidates(ModuleActor actor, Guid company, Guid appointment,
        DispatchSelection selection, long revision, MobileTasks tasks, CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var row = await Current(tenant, company).SingleOrDefaultAsync(a =>
            a.Id == appointment && a.PrivateMemberId == null && !a.Cancelled, ct) ?? throw Missing();
        var branch = AppointmentCalendar.DispatchBranch(row);
        await staff.ForDispatch(tenant, company, branch, null, null, null, ct);
        if (revision != selection.ProjectRevision || row.Revision != selection.AllocationRevision) throw Conflict();
        var task = tasks(actor.UserId, actor.MembershipId).SingleOrDefault(t => t.TaskId == selection.TaskId)
            ?? throw Missing();
        var booking = await db.Set<Allocation>().AsNoTracking().SingleOrDefaultAsync(a =>
            a.TenantId == tenant && a.CompanyId == company && a.AppointmentId == appointment &&
            a.Revision == row.Revision, ct) ?? throw Missing();
        if (row.EmployeeId is not Guid lead) throw Missing();
        var team = AppointmentCalendar.DispatchTeam(booking, lead);

        var now = clock.GetUtcNow().UtcDateTime;
        if (now >= row.EndUtc) throw Conflict();
        var blocks = await availability.Unavailable(tenant, company, booking.Members,
            now > row.StartUtc ? now : row.StartUtc, row.EndUtc, ct);
        var selected = new List<(MobileWorker Person, DispatchCandidate Candidate)>();
        foreach (var employee in booking.Members.Order())
        {
            if (blocks.Any(b => b.EmployeeId == employee)) continue;
            MobileWorker? person;
            try
            {
                person = await staff.ForDispatch(tenant, company, branch, employee, lead, team, ct);
            }
            catch (ModuleException error) when (error.Failure == Failure.NotFound)
            {
                continue;
            }
            if (person is null || person.EmployeeId != employee || person.BranchId != branch ||
                !AppointmentCalendar.BookedFor(row, booking, team, person) ||
                await source.ResolveExactUser(tenant, company, person.MembershipId, ct) is not Guid user ||
                !await source.Active(tenant, company, user, person.MembershipId, ct) ||
                !tasks(user, person.MembershipId).Any(t =>
                    Matches(t, task.TaskId, task.PackageId, task.OrderId, task.SiteId, team))) continue;
            var link = new MobileOrderLink(row.Revision, team, user, selection.CustomerId, selection.ProjectId,
                revision, task.TaskId, task.PackageId, task.OrderId, task.SiteId);
            // Missing comparison inputs must never look like an unused stream.
            if (person.Revision < 1 || person.MembershipId == Guid.Empty || link.UserId == Guid.Empty ||
                link.PackageId == Guid.Empty || link.OrderId == Guid.Empty || link.SiteId == Guid.Empty)
                throw Unavailable();
            selected.Add((person, await PreviewHead(appointment, person, link, ct)));
        }

        // Even a booking without eligible candidates requires an intact contract.
        if (selected.Count == 0 && !await db.Database.SqlQueryRaw<bool>(
            "SELECT scheduling.mobile_orders_grants_ok() IS TRUE AS \"Value\"").SingleAsync(ct)) throw Unavailable();

        // Tenant, project, schedule and personnel are still locked. Revalidate live identity and time last.
        foreach (var (person, candidate) in selected)
            if (!await source.Active(tenant, company, candidate.UserId, person.MembershipId, ct)) throw Conflict();
        await source.CheckSession(ct);
        if (clock.GetUtcNow().UtcDateTime >= row.EndUtc) throw Conflict();
        return new(appointment, row.Revision, branch, team, selection.CustomerId, selection.ProjectId, revision,
            task.TaskId, task.PackageId, task.OrderId, task.SiteId, selected.Select(s => s.Candidate).ToArray());
    }

    private sealed record PreviewRow(bool Trusted, long? Revision, bool? Withdrawn, bool? Matches);

    private async Task<DispatchCandidate> PreviewHead(Guid appointment, MobileWorker person, MobileOrderLink link,
        CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.mobile_action', 'dispatch-preview', true),
                   set_config('craftos.mobile_branch', {person.BranchId.ToString()}, true),
                   set_config('craftos.mobile_employee', {person.EmployeeId.ToString()}, true),
                   set_config('craftos.mobile_appointment', {appointment.ToString()}, true),
                   set_config('craftos.mobile_allocation', {link.AllocationRevision.ToString()}, true),
                   set_config('craftos.mobile_team', {link.TeamId?.ToString() ?? "direct"}, true),
                   set_config('craftos.mobile_staff_version', {person.Revision.ToString()}, true),
                   set_config('craftos.mobile_target', {link.UserId.ToString()}, true),
                   set_config('craftos.mobile_member', {person.MembershipId.ToString()}, true),
                   set_config('craftos.mobile_customer', {link.CustomerId.ToString()}, true),
                   set_config('craftos.mobile_project', {link.ProjectId.ToString()}, true),
                   set_config('craftos.mobile_project_version', {link.ProjectRevision.ToString()}, true),
                   set_config('craftos.mobile_task', {link.TaskId.ToString()}, true),
                   set_config('craftos.mobile_package', {link.PackageId.ToString()}, true),
                   set_config('craftos.mobile_order', {link.OrderId.ToString()}, true),
                   set_config('craftos.mobile_site', {link.SiteId.ToString()}, true)
            """, ct);
        // READ COMMITTED: validate the catalog in the very statement that opens the view.
        // Preserve the guard even if RLS or a changed definition produces no row.
        var head = await db.Database.SqlQueryRaw<PreviewRow>("""
            SELECT guard.trusted AS "Trusted", h.revision AS "Revision",
                   h.withdrawn AS "Withdrawn", h.matches_selected AS "Matches"
            FROM (SELECT scheduling.mobile_orders_grants_ok() IS TRUE AS trusted) AS guard
            LEFT JOIN scheduling.mobile_dispatch_head AS h ON true
            """).SingleAsync(ct);
        if (!head.Trusted) throw Unavailable();
        var state = (head.Revision, head.Withdrawn, head.Matches) switch
        {
            (null, null, null) => "none",
            (> 0, true, false) => "withdrawn",
            (> 0, false, true) => "current",
            (> 0, false, false) => "replacement-required",
            _ => throw Unavailable()
        };
        return new(person.EmployeeId, link.UserId, head.Revision ?? 0, state);
    }
}

public sealed partial class AppointmentCalendar
{
    internal static Guid DispatchBranch(Appointment row) =>
        Plan(row) is { Private: false, Status: "planned" or "confirmed", BranchId: Guid branch } plan &&
        branch != Guid.Empty && plan.EmployeeId == row.EmployeeId ? branch : throw Missing();

    internal static Guid? DispatchTeam(Allocation booking, Guid lead)
    {
        var team = Details(booking).Requirements.TeamId;
        if (booking.Members.Length is < 1 or > 50 || booking.Members.Distinct().Count() != booking.Members.Length ||
            booking.Members.Contains(Guid.Empty) || !booking.Members.Contains(lead) ||
            team == Guid.Empty || team is null && booking.Members.Length != 1) throw Conflict();
        return team;
    }
}
