using System.Globalization;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

public sealed class WorkWarnings(TimeTrackingDbContext db, OwnTimesheets sheets, IWorkWarningStaff staff,
    IWarningAccounts accounts, TimeProvider clock) : IWorkWarnings
{
    private sealed record Subject(WarningEmployee Person, Guid User, string Selection);

    // Owners have implicit Can(...) for every permission but cannot receive a targeted member grant.
    internal static bool Allowed(ModuleActor actor, bool acknowledge) =>
        !actor.Owner && actor.Can("timetracking.self.read") && actor.Can("timetracking.warnings.read") &&
        (!acknowledge || actor.Can("timetracking.warnings.acknowledge"));

    private static bool Reference(string? value) =>
        value is { Length: 64 } && value.All(char.IsAsciiHexDigitUpper);

    private async Task<Subject[]> Eligible(ModuleActor actor, Guid reviewer, Guid company, DateOnly day,
        bool acknowledge, CancellationToken ct)
    {
        if (!Allowed(actor, acknowledge)) throw Forbidden();
        if (day.Year is < 2000 or > 2199) throw Invalid();
        var peers = await staff.Peers(actor.TenantId, company, reviewer, ct);
        var members = await accounts.Members(actor.TenantId, company,
            peers.Select(p => p.MembershipId).Append(actor.MembershipId).ToArray(), ct);
        if (!members.TryGetValue(actor.MembershipId, out var me) || me != actor.UserId) throw Forbidden();
        var subjects = new List<Subject>();
        foreach (var p in peers)
        {
            if (p.EmployeeId == reviewer || p.EmployeeId == Guid.Empty || p.BranchId == Guid.Empty ||
                p.MembershipId == actor.MembershipId || p.MembershipId == Guid.Empty ||
                !members.TryGetValue(p.MembershipId, out var user) || user == actor.UserId || user == Guid.Empty) continue;
            subjects.Add(new(p, user, WarningEvidence.Subject(actor, reviewer, company, day, p, user)));
        }
        return subjects.ToArray();
    }

    private async Task<WorkDayEvaluation> Evaluate(Guid tenant, Guid company, Guid reviewer, Subject selected,
        DateOnly day, CancellationToken ct)
    {
        var person = selected.Person;
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.employee_id', {person.EmployeeId.ToString()}, true),
                   set_config('craftos.reviewer_id', {reviewer.ToString()}, true),
                   set_config('craftos.subject_user_id', {selected.User.ToString()}, true),
                   set_config('craftos.subject_membership_id', {person.MembershipId.ToString()}, true),
                   set_config('craftos.branch_id', {person.BranchId.ToString()}, true),
                   set_config('craftos.operation', 'time_tracking.warning_evaluate', true)
            """, ct);
        return await OwnWorkDay.EvaluateLocked(db, tenant, company, person.EmployeeId, day, (first, last) =>
            staff.ForDay(tenant, company, reviewer, person, day, first, last, ct), ct);
    }

    public Task<WorkWarningPage> Read(Guid tenant, Guid company, DateOnly day, string? after, CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (reviewer, actor) =>
        {
            const int size = 20;
            if (after != null && !Reference(after)) throw Invalid();
            var subjects = await Eligible(actor, reviewer, company, day, false, ct);
            var first = after == null ? 0 : Array.FindIndex(subjects, s => s.Selection == after) + 1;
            if (after != null && first == 0) throw Missing();
            var page = subjects.Skip(first).Take(size).ToArray();
            foreach (var selected in page)
                await db.LockPerson(tenant, company, selected.Person.EmployeeId, ct, shared: true);
            // Memberships and assignments are locked, but an account can be suspended while
            // waiting for a writer. Recheck both sides before loading any warning details.
            if (!await accounts.Enabled(actor.UserId, ct)) throw Forbidden();
            var items = new List<ReviewWarning>();
            foreach (var selected in page)
            {
                if (!await accounts.Enabled(selected.User, ct)) continue;
                var result = await Evaluate(tenant, company, reviewer, selected, day, ct);
                foreach (var warning in result.View.Shifts.SelectMany(s => s.Warnings))
                    items.Add(new(selected.Selection, warning));
            }
            return new WorkWarningPage(items.ToArray(),
                first + page.Length < subjects.Length ? page[^1].Selection : null, Allowed(actor, true));
        }, ct);

    public Task<WarningResult> Acknowledge(Guid tenant, Guid company, DateOnly day, AcknowledgeWarning input,
        CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (reviewer, actor) =>
        {
            if (input.RequestId == Guid.Empty || !Reference(input.Reference) || !Reference(input.Subject)) throw Invalid();
            async Task<Subject> Resolve() => (await Eligible(actor, reviewer, company, day, true, ct))
                .SingleOrDefault(s => s.Selection == input.Subject) ?? throw Missing();

            // Even a replay waits for the employee's writers. Revalidate current bindings
            // before evaluating the effective shift, predecessor and all pinned model revisions.
            var selected = await Resolve();
            var p = selected.Person;
            await db.LockPerson(tenant, company, p.EmployeeId, ct);
            if (!await accounts.Enabled(actor.UserId, ct)) throw Forbidden();
            if (await Resolve() != selected || !await accounts.Enabled(selected.User, ct)) throw Missing();
            var result = await Evaluate(tenant, company, reviewer, selected, day, ct);
            var warning = result.View.Shifts.SelectMany(s => s.Warnings)
                .SingleOrDefault(w => w.Reference == input.Reference) ?? throw Conflict();
            var (basis, evidence) = result.Warnings.Select(w => (Basis: w, Evidence: WarningEvidence.From(w)))
                .Single(pair => pair.Evidence.Reference == warning.Reference);
            var sheet = basis.Current.Key.Id;
            var receipt = new WarningReceipt(warning.Reference, true);
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.timesheet_id', {sheet.ToString()}, true),
                       set_config('craftos.warning_basis', {warning.Reference}, true),
                       set_config('craftos.warning_day', {day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}, true),
                       set_config('craftos.warning_request', {input.RequestId.ToString()}, true),
                       set_config('craftos.operation', 'time_tracking.warning_acknowledge', true)
                """, ct);
            if (warning.Acknowledged)
            {
                // RLS now selects only an exact match for the same actor, subject, branch, day and request.
                if (!await db.Acknowledgements(tenant, company, p.EmployeeId)
                    .AnyAsync(a => a.BasisKey == warning.Reference, ct)) throw Conflict();
                return new WarningResult(receipt, false);
            }
            db.Add(new WarningAcknowledgement(tenant, company, p.EmployeeId, sheet, evidence.Reference,
                evidence.Document, p.BranchId, selected.User, p.MembershipId, reviewer, actor.UserId,
                actor.MembershipId, input.RequestId, day, clock.GetUtcNow().UtcDateTime));
            await db.SaveChangesAsync(ct);
            return new WarningResult(receipt, true);
        }, ct);
}
