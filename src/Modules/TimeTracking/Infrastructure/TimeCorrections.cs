using CraftOS.Context;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

public sealed partial class TimeCorrections(TimeTrackingDbContext db, OwnTimesheets sheets, ICorrectionScope scope)
    : ITimeCorrections
{
    public Task<CorrectionHistory> History(Guid tenant, Guid company, Guid sheet, CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (employee, actor) =>
        {
            if (!CorrectionRules.Own(actor, false)) throw Forbidden();
            if (sheet == Guid.Empty) throw Invalid();
            await db.LockPerson(tenant, company, employee, ct, shared: true);
            var state = await db.CurrentShift(new(tenant, company, employee, sheet), ct);
            var work = CorrectionRules.LastWork(state.Effective);
            var rows = await (from c in db.Set<Correction>().AsNoTracking()
                              join d in db.Set<CorrectionDecision>().AsNoTracking()
                                  on new { c.TenantId, c.CompanyId, c.Id }
                                  equals new { d.TenantId, d.CompanyId, Id = d.CorrectionId } into decisions
                              from d in decisions.DefaultIfEmpty()
                              where c.TenantId == tenant && c.CompanyId == company &&
                                  c.EmployeeId == employee && c.TimesheetId == sheet
                              orderby c.Sequence descending
                              select new { Request = c, Decision = d == null ? null :
                                  new DecisionView(d.Approved, d.DecidedAt) }).ToArrayAsync(ct);
            var canRequest = work.HasValue && CorrectionRules.Own(actor, true) &&
                rows.All(r => r.Decision != null) &&
                await scope.Branch(tenant, company, employee, actor.UserId, actor.MembershipId, ct) is not null;
            var items = rows.Select(r => new CorrectionEntry(CorrectionRules.View(r.Request), r.Decision)).ToArray();
            return new CorrectionHistory(OwnTimeRules.View(state.Original), OwnTimeRules.View(state.Effective),
                state.Version, work?.Start.UtcDateTime, work?.End.UtcDateTime, canRequest, items);
        }, ct);

    public Task<CorrectionResult> Request(Guid tenant, Guid company, Guid sheet, RequestCorrection input,
        CancellationToken ct) =>
        sheets.Scope(tenant, company, true, async (employee, actor) =>
        {
            if (!CorrectionRules.Own(actor, true)) throw Forbidden();
            if (sheet == Guid.Empty) throw Invalid();
            var branch = await scope.Branch(tenant, company, employee, actor.UserId, actor.MembershipId, ct)
                ?? throw Forbidden();
            var (end, reason) = CorrectionRules.Validate(input);
            var own = db.Set<Correction>().AsNoTracking().Where(c =>
                c.TenantId == tenant && c.CompanyId == company && c.EmployeeId == employee);
            var previous = await own.SingleOrDefaultAsync(c => c.RequestId == input.RequestId, ct);
            if (previous is not null)
            {
                if (previous.TimesheetId != sheet || previous.ActorId != actor.UserId || previous.BranchId != branch ||
                    previous.MembershipId != actor.MembershipId || previous.BaseVersion != input.BaseVersion ||
                    previous.ProposedEndUtcTicks != end || previous.Reason != reason) throw Conflict();
                return new CorrectionResult(new(previous.Id), false);
            }

            var key = new TimesheetKey(tenant, company, employee, sheet);
            var state = await db.CurrentShift(key, ct);
            if (state.Version != input.BaseVersion || await db.Pending(tenant, company)
                .AnyAsync(c => c.EmployeeId == employee && c.TimesheetId == sheet, ct)) throw Conflict();
            var work = CorrectionRules.LastWork(state.Effective) ?? throw Invalid();
            if (work.End.UtcTicks == end) throw Invalid();
            var proposed = CorrectionRules.Apply(state.Original, end);
            if (await db.Windows(tenant, company, employee).AnyAsync(s => s.Id != sheet &&
                s.StartUtcTicks < proposed.End.UtcTicks && proposed.Start.UtcTicks < s.EndUtcTicks, ct)) throw Conflict();
            var sequence = await own.Where(c => c.TimesheetId == sheet).MaxAsync(c => (long?)c.Sequence, ct) ?? 0;

            // Check every stored span, including work on sites no longer visible to the
            // applicant. No project identifiers or billability leave the allocation store.
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.timesheet_id', {sheet.ToString()}, true),
                       set_config('craftos.operation', 'time_tracking.allocations', true)
                """, ct);
            var spans = await db.Set<Allocation>().AsNoTracking().Where(a => a.TenantId == tenant &&
                a.CompanyId == company && a.EmployeeId == employee && a.TimesheetId == sheet)
                .Select(a => new { a.StartUtcTicks, a.EndUtcTicks }).ToArrayAsync(ct);
            if (spans.Any(a => !AllocationRules.Covered(proposed, a.StartUtcTicks, a.EndUtcTicks))) throw Conflict();

            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.branch_id', {branch.ToString()}, true),
                       set_config('craftos.operation', 'time_tracking.correct', true)
                """, ct);
            var id = Guid.CreateVersion7();
            db.Add(new Correction(tenant, company, employee, sheet, id, branch, actor.UserId, actor.MembershipId,
                input.RequestId, DateTime.UtcNow, sequence + 1, state.Version, work.Start.UtcTicks,
                work.End.UtcTicks, end, proposed.End.UtcTicks, reason));
            await db.SaveChangesAsync(ct);
            // A later approval can only affect these months. Invalidate a pending
            // submission now, while the applicant still holds the person lock.
            await db.InvalidatePeriods(key, state.Effective.Start.UtcTicks,
                Math.Max(state.Effective.End.UtcTicks, proposed.End.UtcTicks), ct);
            return new CorrectionResult(new(id), true);
        }, ct);
}
