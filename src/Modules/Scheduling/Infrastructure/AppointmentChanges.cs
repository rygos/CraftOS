using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Scheduling.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class AppointmentCalendar
{
    private static void Authorize(CalendarScope scope, AppointmentPlan plan)
    {
        if (!scope.CanEdit(plan.EmployeeId) || (plan.Channel is not null && !scope.Access.Notify)) throw Forbidden();
        if (plan.BranchId is Guid branch && !scope.Roster.Branches.Any(b => b.Id == branch)) throw Invalid();
        if (plan.EmployeeId is not Guid employee) return;
        var person = scope.People[employee];
        if (plan.Private && !person.Self) throw Forbidden();
        if (!person.Active && plan.Status != "cancelled") throw Conflict();
    }

    public Task<CalendarEntry[]> Create(Guid tenant, Guid company, NewAppointments input, CancellationToken ct) =>
        Scope(tenant, company, true, async scope =>
        {
            var plans = CalendarRules.Series(input);
            Authorize(scope, plans[0]);
            var first = await Versions(scope).SingleOrDefaultAsync(r =>
                r.SeriesId == input.RequestId && r.Position == 1 && r.Revision == 1, ct);
            if (first is not null)
            {
                if (scope.Hidden(first) || first.ActorId != scope.User || Plan(first) != plans[0] ||
                    first.Count != input.Count || first.EveryWeeks != input.EveryWeeks) throw Conflict();
                var existing = await Current(scope).Where(r => r.SeriesId == input.RequestId)
                    .OrderBy(r => r.Position).ToArrayAsync(ct);
                if (existing.Any(r => !scope.CanRead(r) || scope.Hidden(r))) throw Forbidden();
                return await Entries(scope, existing, ct);
            }
            var destination = await Recipient(scope, plans[0].Channel, ct);
            var events = new List<CalendarEntry>();
            for (var i = 0; i < plans.Length; i++)
            {
                var slot = Build(scope, plans[i], input.RequestId, i + 1, plans.Length, input.EveryWeeks);
                events.Add(await Append(scope, slot, plans[i], null, destination, ct));
            }
            await db.SaveChangesAsync(ct);
            return events.ToArray();
        }, ct);

    public Task<CalendarEntry> Change(Guid tenant, Guid company, Guid id, EditAppointment input, CancellationToken ct) =>
        Revise(tenant, company, id, input.Revision, _ => input.Plan, input.RequiredQualificationId, ct);

    public Task<CalendarEntry> Move(Guid tenant, Guid company, Guid id, MoveAppointment input, CancellationToken ct) =>
        Revise(tenant, company, id, input.Revision, before => CalendarRules.Move(before, input),
            input.RequiredQualificationId, ct);

    private Task<CalendarEntry> Revise(Guid tenant, Guid company, Guid id, long revision,
        Func<AppointmentPlan, AppointmentPlan?> update, Guid? selectedQualification, CancellationToken ct) =>
        Scope(tenant, company, true, async scope =>
        {
            var current = await Current(scope).SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw Missing();
            if (!scope.CanRead(current) || scope.Hidden(current)) throw Missing();
            var before = Plan(current);
            if (!scope.CanEdit(current.EmployeeId) || (before.Channel is not null && !scope.Access.Notify)) throw Forbidden();
            if (current.Revision != revision || current.Cancelled) throw Conflict();
            var plan = CalendarRules.Validate(update(before), false);
            Authorize(scope, plan);
            if (plan.Private != before.Private || (before.Private && plan.EmployeeId != before.EmployeeId) ||
                plan.Channel != before.Channel || (before.Status == "confirmed" && plan.Status == "planned") ||
                (plan.Status == "cancelled" && plan != (before with { Status = "cancelled" }))) throw Invalid();
            WorkResources? replacement = null;
            if (selectedQualification is Guid required)
            {
                if (!scope.CanSelectQualification || scope.Resources?.CanBook != true) throw Forbidden();
                if (required == Guid.Empty || plan.Status == "cancelled") throw Invalid();
                var booking = await AllocationFor(scope, id, revision, ct) ?? throw Invalid();
                replacement = Details(booking).Requirements with { RequiredQualificationId = required };
            }
            if (before == plan && replacement is null) return (await Entries(scope, [current], ct)).Single();
            var destination = await Recipient(scope, plan.Channel, ct);
            var row = Build(scope, plan, current.SeriesId, current.Position, current.Count, current.EveryWeeks, current);
            var result = await Append(scope, row, plan, before, destination, ct, replacement);
            await db.SaveChangesAsync(ct);
            return result;
        }, ct);

    private static Appointment Build(CalendarScope scope, AppointmentPlan plan, Guid series, int position,
        int count, int weeks, Appointment? previous = null)
    {
        var start = CalendarRules.Start(plan.Day, plan.At, plan.Zone);
        return new(scope.Tenant, scope.Company, previous?.Id ?? Guid.CreateVersion7(), (previous?.Revision ?? 0) + 1,
            series, position, count, weeks, previous?.OriginalDay ?? plan.Day, plan.EmployeeId,
            plan.Private ? scope.Member : null, start, start.AddMinutes(plan.Minutes), plan.Status == "cancelled",
            JsonSerializer.Serialize(plan), scope.User, DateTime.UtcNow);
    }

    private async Task<CalendarEntry> Append(CalendarScope scope, Appointment row, AppointmentPlan plan,
        AppointmentPlan? before, string? destination, CancellationToken ct, WorkResources? requirements = null)
    {
        var allocated = await Allocate(scope, row, plan, requirements, ct);
        db.Add(row);
        var delivery = Delivery(row, plan, before, destination);
        if (delivery is not null) db.Add(delivery);
        return scope.View(row, delivery, allocated);
    }

    private async Task<string?> Recipient(CalendarScope scope, CustomerChannel? channel, CancellationToken ct)
    {
        if (channel is null) return null;
        var customer = await customers.Read(scope.Tenant, channel.CustomerId, ct);
        if (!customer.Rights.ReadContacts) throw Forbidden();
        var contact = customer.Contacts?.SingleOrDefault(c => c.Id == channel.ContactId) ?? throw Invalid();
        if (customer.Customer.Archived || contact.Revision != channel.Revision ||
            string.IsNullOrEmpty(contact.Email) || contact.Email.Length > 254 ||
            !contact.Email.EndsWith(".test", StringComparison.OrdinalIgnoreCase)) return null;
        return contact.Email;
    }

    private static TestEnvelope? Delivery(Appointment row, AppointmentPlan plan, AppointmentPlan? before, string? destination)
    {
        if (plan.Channel is null || CalendarRules.Notice(before?.Status, plan.Status!) is not { } kind) return null;
        var status = !plan.Channel.Enabled ? "disabled" : destination is null ? "blocked" :
            destination.EndsWith("@unavailable.test", StringComparison.OrdinalIgnoreCase) ? "failed" : "delivered";
        return new(row.TenantId, row.CompanyId, row.Id, row.Revision, kind, status,
            status == "delivered" ? destination : null, status == "delivered" ? CalendarRules.Message(kind, plan) : null,
            row.ActorId, row.OccurredAt);
    }
}
