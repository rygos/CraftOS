using System.Globalization;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

public sealed class OwnWorkDay(TimeTrackingDbContext db, OwnTimesheets sheets, IOwnWorkModels models) : IOwnWorkDay
{
    internal static bool Allowed(ModuleActor actor) =>
        actor.Can("timetracking.self.read") && actor.Can("timetracking.self.evaluate");

    public async Task<WorkDayView> Evaluate(Guid tenant, Guid company, DateOnly day, CancellationToken ct) =>
        (await EvaluateWithBasis(tenant, company, day, ct)).View;

    internal Task<WorkDayEvaluation> EvaluateWithBasis(Guid tenant, Guid company, DateOnly day, CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (employee, actor) =>
        {
            if (!Allowed(actor)) throw Forbidden();
            if (day.Year is < 2000 or > 2199) throw Invalid();
            // Scope already holds the shared HR lock. Never mix different effective correction versions.
            await db.LockPerson(tenant, company, employee, ct, shared: true);
            return await EvaluateLocked(db, tenant, company, employee, day,
                (first, last) => models.ForDay(tenant, company, employee, day, first, last, ct), ct);
        }, ct);

    // Both callers hold the tenant, staff and subject locks. The HR caller independently
    // verifies the other person's branch, account, membership and profile selection.
    internal static async Task<WorkDayEvaluation> EvaluateLocked(TimeTrackingDbContext db, Guid tenant,
        Guid company, Guid employee, DateOnly day, Func<DateOnly, DateOnly, Task<AssignedWorkModel[]>> rules,
        CancellationToken ct)
    {
        var (start, end) = WorkingTimeDay.Window(day);
        var windows = db.Windows(tenant, company, employee);
        var keys = await windows.Where(s => s.StartUtcTicks < end.UtcTicks && start.UtcTicks < s.EndUtcTicks)
            .OrderBy(s => s.StartUtcTicks).Select(s => s.Id).ToArrayAsync(ct);
        var states = new List<VersionedShift>(keys.Length);
        foreach (var id in keys)
            states.Add(await db.CurrentShift(new(tenant, company, employee, id), ct));

        var first = start;
        var last = end;
        PreviousEnd? prior = null;
        if (states.Count != 0)
        {
            if (states[0].Effective.Start < first) first = states[0].Effective.Start;
            if (states[^1].Effective.End > last) last = states[^1].Effective.End;
            prior = await db.PreviousShiftEnd(tenant, company, employee, first.UtcTicks, ct);
        }

        var assigned = await rules(WorkingTimeDay.LocalDate(first), WorkingTimeDay.LocalDate(last.AddTicks(-1)));
        var result = Project(day, assigned, states, prior, DateTime.UtcNow);
        if (result.Warnings.Count == 0) return result;

        var shifts = result.View.Shifts;
        var references = shifts.SelectMany(s => s.Warnings).Select(w => w.Reference).ToArray();
        var known = await db.Acknowledgements(tenant, company, employee).Where(w => references.Contains(w.BasisKey))
            .Select(w => w.BasisKey).ToHashSetAsync(ct);
        foreach (var shift in shifts)
            for (var i = 0; i < shift.Warnings.Length; i++)
                if (known.Contains(shift.Warnings[i].Reference))
                    shift.Warnings[i] = shift.Warnings[i] with { Acknowledged = true };
        return result;
    }

    private static string Ticks(TimeSpan value) => value.Ticks.ToString(CultureInfo.InvariantCulture);

    internal static WorkDayEvaluation Project(DateOnly day, AssignedWorkModel[] assigned, IEnumerable<VersionedShift> states,
        PreviousEnd? prior, DateTime evaluatedAt)
    {
        var (start, end) = WorkingTimeDay.Window(day);
        var models = assigned.Select(m => new DayModel(m.From, m.UntilExclusive, TimeSpan.FromMinutes(m.TargetMinutes),
            new(m.CreditWork, m.CreditTravel, m.CreditBreak, TimeSpan.FromMinutes(m.MaximumShiftMinutes),
                TimeSpan.FromMinutes(m.MinimumRestMinutes)))).ToArray();
        var rows = states.OrderBy(s => s.Effective.Start).ToArray();
        var shifts = rows.Select(s => s.Effective).Select(s => new TimeShift(s.Start, s.End, s.Intervals));
        var report = WorkingTimeDay.Evaluate(day, models, shifts, prior?.End);
        AppliedWorkModel? model = null;
        if (report.Target.HasValue)
        {
            var m = assigned[Array.FindIndex(models, candidate => candidate.Includes(day))];
            model = new(m.ModelId, m.ModelRevision, m.Name, m.AssignmentId, m.AssignmentRevision,
                m.From, m.UntilExclusive, m.CreditWork, m.CreditTravel, m.CreditBreak,
                m.MaximumShiftMinutes, m.MinimumRestMinutes);
        }

        var warnings = new List<WarningBasis>();
        var checks = new WorkShiftCheck[report.Shifts.Count];
        var previous = prior;
        for (var index = 0; index < checks.Length; index++)
        {
            var s = report.Shifts[index];
            var current = rows[index].Reference;
            var bases = WarningBasis.For(s, current, previous, assigned).ToArray();
            warnings.AddRange(bases);
            checks[index] = new WorkShiftCheck(current.Key.Id, current.Version,
                s.StartUtc.UtcDateTime, s.EndUtc.UtcDateTime, s.RulesClear,
                previous.HasValue ? Ticks(s.StartUtc - previous.Value.End) : null,
                bases.Select(basis =>
                {
                    var w = basis.Warning;
                    return new WorkWarning(w.Kind.ToString(), w.StartUtc.UtcDateTime, w.EndUtc.UtcDateTime,
                        Ticks(w.Actual), Ticks(w.Limit)) { Reference = WarningEvidence.From(basis).Reference };
                }).ToArray());
            previous = new(current, s.EndUtc);
        }
        var actual = report.Recorded;
        var view = new WorkDayView(day, start.UtcDateTime, end.UtcDateTime, evaluatedAt, report.Status.ToString(), model,
            new(Ticks(actual.Work), Ticks(actual.Travel), Ticks(actual.Break)), Ticks(report.Gaps),
            report.Target is { } target ? Ticks(target) : null,
            report.Credited is { } credited ? Ticks(credited) : null,
            report.Difference is { } difference ? Ticks(difference) : null,
            report.Overtime is { } overtime ? Ticks(overtime) : null, checks);
        return new(view, warnings.AsReadOnly());
    }
}
