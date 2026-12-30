using System.Data;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using CraftOS.Scheduling.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class MobileOrders(SchedulingDbContext db, ITenantGate gate, IMobileOrderSource source,
    IMobileWorkforce staff, IPlanningAvailability availability, TimeProvider clock) : IMobileOrders, IMobileOrderCapture
{
    private static bool Allowed(ModuleActor actor, Guid company, bool dispatch) =>
        actor.Companies.Any(c => c.Id == company) && actor.Can("crm.customers.read") &&
        actor.Can("crm.properties.read") && actor.Can("projects.directory.read") && actor.Can("projects.orders.read") &&
        (dispatch
            ? actor.Can("scheduling.mobile.assign") && actor.Can("scheduling.dispatch.read") &&
              actor.Can("scheduling.dispatch.edit") && actor.Can("scheduling.resources.read") &&
              actor.Can("scheduling.resources.book") && actor.Can("projects.directory.edit")
            : actor.Can("scheduling.mobile.read") && actor.Can("scheduling.personal.read"));

    private Task<T> Scope<T>(Guid tenant, Guid company, bool dispatch, Func<ModuleActor, Task<T>> action,
        CancellationToken ct, bool preview = false) =>
        db.RunScoped(gate, tenant, "scheduling.read",
            actor => source.IsSession && (preview ? MayPreview(actor, company) : Allowed(actor, company, dispatch)),
            async actor =>
            {
                var schedule = tenant.ToString("N");
                var people = $"{tenant:N}/{company:N}";
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                // The enclosing CRM and Projects reads retain their locks through the scheduling commit.
                if (dispatch && !preview)
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.schedule'), hashtext({schedule}))", ct);
                else
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.schedule'), hashtext({schedule}))", ct);
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.personnel'), hashtext({people}))", ct);
                await source.CheckSession(ct);
                return await action(actor);
            }, ct, IsolationLevel.ReadCommitted);

    private IQueryable<Appointment> Current(Guid tenant, Guid company)
    {
        var all = db.Set<Appointment>().AsNoTracking().Where(r => r.TenantId == tenant && r.CompanyId == company);
        return all.Where(b => !all.Any(later => later.Id == b.Id && later.Revision > b.Revision));
    }

    private IQueryable<MobileOrderAssignment> Stream(Guid tenant, Guid company, Guid branch, Guid employee) =>
        db.Set<MobileOrderAssignment>().AsNoTracking().Where(r => r.TenantId == tenant &&
            r.CompanyId == company && r.BranchId == branch && r.EmployeeId == employee);

    internal static bool Matches(ReleasedTask task, Guid taskId, Guid package, Guid order, Guid site, Guid? team) =>
        (team.HasValue || task.Direct) && task.TaskId == taskId && task.PackageId == package &&
        task.OrderId == order && task.SiteId == site;

    private static void Validate(Guid tenant, Guid company, Guid appointment, Guid employee, ChangeMobileOrder input)
    {
        var link = input.Link;
        if (tenant == Guid.Empty || company == Guid.Empty || appointment == Guid.Empty || employee == Guid.Empty ||
            input.RequestId == Guid.Empty || input.BranchId == Guid.Empty || input.Revision is < 0 or long.MaxValue ||
            input.Withdraw != (link is null) || input.Withdraw && input.Revision == 0) throw Invalid();
        if (link is not null && (link.AllocationRevision < 1 || link.ProjectRevision < 1 || link.UserId == Guid.Empty ||
            link.TeamId == Guid.Empty || link.CustomerId == Guid.Empty || link.ProjectId == Guid.Empty ||
            link.TaskId == Guid.Empty || link.PackageId == Guid.Empty || link.OrderId == Guid.Empty ||
            link.SiteId == Guid.Empty)) throw Invalid();
    }

    public Task<MobileOrderReceipt> Change(Guid tenant, Guid company, Guid appointment, Guid employee,
        ChangeMobileOrder input, CancellationToken ct) =>
        gate.WithActor(tenant, actor =>
        {
            if (!source.IsSession || !Allowed(actor, company, true)) throw Forbidden();
            Validate(tenant, company, appointment, employee, input);

            Task<MobileOrderReceipt> Write(long revision, MobileTasks tasks) =>
                Scope(tenant, company, true, current =>
                    Append(current, company, appointment, employee, input, revision, tasks, ct), ct);

            // A stale project, a cancelled booking or a departed worker must not block a withdrawal.
            return input.Link is { } link
                ? source.WithProject(tenant, company, link.CustomerId, link.ProjectId, true, Write, ct)
                : Write(0, (_, _) => []);
        }, ct);

    private sealed record Evidence(long Revision, Guid RequestId, bool Withdrawn,
        long EmployeeRevision, Guid MembershipId, MobileOrderLink Link);

    private async Task<MobileOrderReceipt> Append(ModuleActor actor, Guid company, Guid appointment,
        Guid employee, ChangeMobileOrder input, long projectRevision, MobileTasks tasks, CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var branch = input.BranchId;
        var row = input.Withdraw ? null : await Current(tenant, company)
            .SingleOrDefaultAsync(b => b.Id == appointment && b.PrivateMemberId == null, ct);
        var person = await staff.ForDispatch(tenant, company, branch, input.Withdraw ? null : employee,
            row?.EmployeeId, input.Link?.TeamId, ct);
        if (input.Link is { } link)
        {
            if (row is null || !AppointmentCalendar.InBranch(row, branch) ||
                person is null || person.EmployeeId != employee || person.BranchId != branch ||
                !await source.Active(tenant, company, link.UserId, person.MembershipId, ct)) throw Missing();
            if (projectRevision != link.ProjectRevision) throw Conflict();
            if (!tasks(link.UserId, person.MembershipId).Any(t =>
                Matches(t, link.TaskId, link.PackageId, link.OrderId, link.SiteId, link.TeamId))) throw Missing();
            await CheckBooking(row, link, person, ct);
        }

        var action = input.Withdraw ? "withdraw" : "assign";
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.mobile_branch', {branch.ToString()}, true),
                   set_config('craftos.mobile_employee', {employee.ToString()}, true),
                   set_config('craftos.mobile_appointment', {appointment.ToString()}, true),
                   set_config('craftos.mobile_request', {input.RequestId.ToString()}, true),
                   set_config('craftos.mobile_target', {input.Link?.UserId.ToString() ?? ""}, true),
                   set_config('craftos.mobile_member', {person?.MembershipId.ToString() ?? ""}, true),
                   set_config('craftos.mobile_staff_version', {person?.Revision.ToString() ?? ""}, true),
                   set_config('craftos.mobile_action', {action}, true)
            """, ct);
        var stream = Stream(tenant, company, branch, employee).Where(r => r.AppointmentId == appointment);
        var head = await stream.OrderByDescending(r => r.Revision)
            .Select(r => new Evidence(r.Revision, r.RequestId, r.Withdrawn, r.EmployeeRevision, r.MembershipId,
                new(r.AllocationRevision, r.TeamId, r.UserId, r.CustomerId, r.ProjectId, r.ProjectRevision,
                    r.TaskId, r.PackageId, r.OrderId, r.SiteId))).FirstOrDefaultAsync(ct);

        // Successful replays require the exact head, the same issuing membership and freshly validated sources.
        if (head != null && head.RequestId == input.RequestId)
        {
            await db.Database.ExecuteSqlRawAsync("SELECT set_config('craftos.mobile_action', 'receipt', true)", ct);
            if (head.Revision != input.Revision + 1 || head.Withdrawn != input.Withdraw ||
                !input.Withdraw && (head.Link != input.Link || head.EmployeeRevision != person?.Revision ||
                    head.MembershipId != person.MembershipId) ||
                !await stream.AnyAsync(r => r.RequestId == input.RequestId, ct)) throw Conflict();
            return new(head.Revision, head.Withdrawn);
        }
        if ((head?.Revision ?? 0) != input.Revision || input.Withdraw && head is not { Withdrawn: false })
            throw Conflict();

        var data = input.Link ?? head!.Link;
        var revision = input.Revision + 1;
        db.Add(new MobileOrderAssignment(tenant, company, branch, appointment, employee, revision, head?.Revision,
            Guid.NewGuid(), input.RequestId, input.Withdraw, data.AllocationRevision, data.TeamId,
            person?.Revision ?? head!.EmployeeRevision, data.UserId, person?.MembershipId ?? head!.MembershipId,
            data.CustomerId, data.ProjectId, data.ProjectRevision, data.TaskId, data.PackageId, data.OrderId, data.SiteId,
            actor.UserId, actor.MembershipId, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync(ct);
        return new(revision, input.Withdraw);
    }

    private async Task CheckBooking(Appointment row, MobileOrderLink link, MobileWorker person, CancellationToken ct)
    {
        if (row.Revision != link.AllocationRevision) throw Conflict();
        var booking = await db.Set<Allocation>().AsNoTracking().SingleOrDefaultAsync(a =>
            a.TenantId == row.TenantId && a.CompanyId == row.CompanyId && a.AppointmentId == row.Id &&
            a.Revision == link.AllocationRevision, ct) ?? throw Missing();
        if (!AppointmentCalendar.BookedFor(row, booking, link.TeamId, person)) throw Missing();
        var now = clock.GetUtcNow().UtcDateTime;
        var start = row.StartUtc < now ? now : row.StartUtc;
        if (start >= row.EndUtc || (await availability.Unavailable(row.TenantId, row.CompanyId, [person.EmployeeId],
            start, row.EndUtc, ct)).Length != 0) throw Conflict();
    }
}

public sealed partial class AppointmentCalendar
{
    internal static bool InBranch(Appointment row, Guid branch) => Plan(row).BranchId == branch;

    internal static bool BookedFor(Appointment row, Allocation booking, Guid? team, MobileWorker person) =>
        !row.Cancelled && row.PrivateMemberId == null && row.EmployeeId is Guid lead &&
        row.Id == booking.AppointmentId && row.Revision == booking.Revision &&
        row.TenantId == booking.TenantId && row.CompanyId == booking.CompanyId &&
        Plan(row) is { Private: false, Status: "planned" or "confirmed" } plan &&
        plan.BranchId == person.BranchId && plan.EmployeeId == lead &&
        Details(booking).Requirements.TeamId == team && booking.Members.Contains(person.EmployeeId) &&
        (team.HasValue ? team == person.TeamId && booking.Members.Contains(lead) :
            booking.Members.Length == 1 && person.EmployeeId == lead);
}
