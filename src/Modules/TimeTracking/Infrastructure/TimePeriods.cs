using System.Text.Json;
using CraftOS.Context;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

public sealed partial class TimePeriods(TimeTrackingDbContext db, OwnTimesheets sheets, ICorrectionScope scope,
    TimeProvider clock) : ITimePeriods
{
    private static SubmittedPeriod View(PeriodSubmission row, bool stale) =>
        new(row.Id, row.Month, row.Version, row.PreviousId, row.SubmittedAt,
            JsonSerializer.Deserialize<PeriodReport>(row.Report) ?? throw Conflict(), stale);

    private async Task<Guid> OpenOwn(Guid tenant, Guid company, Guid employee, ModuleActor actor,
        bool write, CancellationToken ct)
    {
        if (!PeriodRules.Own(actor)) throw Forbidden();
        await db.LockPerson(tenant, company, employee, ct, shared: !write);
        var branch = await scope.Branch(tenant, company, employee, actor.UserId, actor.MembershipId, ct)
            ?? throw Forbidden();
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.branch_id', {branch.ToString()}, true),
                   set_config('craftos.operation', 'time_tracking.period_self', true)
            """, ct);
        return branch;
    }

    private sealed record State(MonthSnapshot Snapshot, PeriodSubmission? Latest, PeriodSubmission? Approved,
        string? Blocked, string? Preview);

    private async Task<State> Current(ModuleActor actor, Guid company, Guid employee, Guid branch,
        PeriodRange range, CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var history = db.Periods(tenant, company).Where(p => p.EmployeeId == employee && p.Month == range.Month)
            .OrderByDescending(p => p.Version);
        var latest = await history.FirstOrDefaultAsync(ct);
        var approved = await history.FirstOrDefaultAsync(p => db.Set<PeriodDecision>().Any(d =>
            d.TenantId == tenant && d.CompanyId == company && d.PeriodId == p.Id && d.Approved), ct);
        var open = await db.OpenPeriods(tenant, company)
            .AnyAsync(p => p.EmployeeId == employee && p.Month == range.Month, ct);

        var stamp = await db.HasPendingStamp(tenant, company, employee, range, ct);
        var (snapshot, pending) = await db.MonthSources(tenant, company, employee, range, ct);
        var blocked = stamp ? "Stamp" : open ? "Pending" : pending ? "Correction" :
            approved?.SourceKey == snapshot.SourceKey ? "Unchanged" :
            approved is null && snapshot.Report.Intervals.Length == 0 ? "Empty" : null;
        return new(snapshot, latest, approved, blocked, blocked is null ?
            PeriodRules.Preview(actor, company, employee, branch, range, latest?.Id, snapshot.SourceKey) : null);
    }

    public Task<OwnPeriod> Read(Guid tenant, Guid company, string month, CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (employee, actor) =>
        {
            var branch = await OpenOwn(tenant, company, employee, actor, false, ct);
            var range = PeriodRange.Closed(month, clock.GetUtcNow());
            var current = await Current(actor, company, employee, branch, range, ct);
            await db.Database.ExecuteSqlRawAsync(
                "SELECT set_config('craftos.operation', 'time_tracking.period_self', true)", ct);
            var conflicts = db.PeriodConflicts(tenant, company);
            var withdrawals = db.Withdrawals(tenant, company);
            var rows = await (from p in db.Periods(tenant, company)
                              join d in db.Set<PeriodDecision>().AsNoTracking()
                                  on new { p.TenantId, p.CompanyId, p.Id }
                                  equals new { d.TenantId, d.CompanyId, Id = d.PeriodId } into decisions
                              from d in decisions.DefaultIfEmpty()
                              where p.EmployeeId == employee && p.Month == month
                              orderby p.Version descending
                              select new
                              {
                                  Submission = p, Stale = conflicts.Any(f => f.PeriodId == p.Id),
                                  WithdrawnAt = withdrawals.Where(w => w.PeriodId == p.Id)
                                      .Select(w => (DateTime?)w.WithdrawnAt).SingleOrDefault(),
                                  Decision = d == null ? null : new DecisionView(d.Approved, d.DecidedAt)
                              }).ToArrayAsync(ct);
            var items = rows.Select(r =>
            {
                var open = r.Decision is null && r.WithdrawnAt is null;
                return new PeriodEntry(View(r.Submission, r.Stale && open), r.Decision, r.WithdrawnAt,
                    open && r.Submission.ActorId == actor.UserId && r.Submission.MembershipId == actor.MembershipId);
            }).ToArray();
            return new OwnPeriod(month, current.Snapshot.Report, current.Blocked, current.Preview, items);
        }, ct);

    public Task<PeriodResult> Withdraw(Guid tenant, Guid company, Guid id, WithdrawPeriod input, CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (employee, actor) =>
        {
            if (id == Guid.Empty || input.RequestId == Guid.Empty) throw Invalid();
            // Keep the current active binding, but deliberately allow a different branch.
            // Every decision on this request waits for the same employee lock.
            await OpenOwn(tenant, company, employee, actor, true, ct);
            var receipt = await db.Periods(tenant, company).Where(p => p.EmployeeId == employee && p.Id == id &&
                p.ActorId == actor.UserId && p.MembershipId == actor.MembershipId)
                .Select(p => new PeriodReceipt(p.Id, p.Version)).SingleOrDefaultAsync(ct) ?? throw Missing();
            var prior = await db.Withdrawals(tenant, company).Where(w => w.PeriodId == id)
                .Select(w => (Guid?)w.RequestId).SingleOrDefaultAsync(ct);
            if (prior.HasValue)
                return prior.Value == input.RequestId ? new PeriodResult(receipt, false) : throw Conflict();
            if (await db.Set<PeriodDecision>().AnyAsync(d =>
                d.TenantId == tenant && d.CompanyId == company && d.PeriodId == id, ct)) throw Conflict();

            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.period_id', {id.ToString()}, true),
                       set_config('craftos.withdrawal_id', {input.RequestId.ToString()}, true)
                """, ct);
            db.Add(new PeriodWithdrawal(tenant, company, id, actor.UserId, input.RequestId, clock.GetUtcNow().UtcDateTime));
            await db.SaveChangesAsync(ct);
            return new PeriodResult(receipt, true);
        }, ct);

    public Task<PeriodResult> Submit(Guid tenant, Guid company, string month, SubmitPeriod input, CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (employee, actor) =>
        {
            var branch = await OpenOwn(tenant, company, employee, actor, true, ct);
            if (input.RequestId == Guid.Empty || input.Preview is not { Length: 64 } ||
                !input.Preview.All(char.IsAsciiHexDigit)) throw Invalid();
            var range = PeriodRange.Closed(month, clock.GetUtcNow());
            var prior = await db.Periods(tenant, company).SingleOrDefaultAsync(p =>
                p.ActorId == actor.UserId && p.RequestId == input.RequestId, ct);
            if (prior is not null)
            {
                if (prior.EmployeeId != employee || prior.MembershipId != actor.MembershipId || prior.BranchId != branch ||
                    prior.Month != month || prior.Preview != input.Preview) throw Conflict();
                return new PeriodResult(new(prior.Id, prior.Version), false);
            }

            var current = await Current(actor, company, employee, branch, range, ct);
            if (current.Blocked is not null || current.Preview != input.Preview) throw Conflict();
            var id = Guid.CreateVersion7();
            var version = checked((current.Latest?.Version ?? 0) + 1);
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.period_id', {id.ToString()}, true),
                       set_config('craftos.operation', 'time_tracking.period_submit', true)
                """, ct);
            var submission = new PeriodSubmission(tenant, company, employee, id, branch, actor.UserId, actor.MembershipId,
                input.RequestId, clock.GetUtcNow().UtcDateTime, month, range.Start, range.End, version,
                current.Approved?.Id, input.Preview, current.Snapshot.SourceKey,
                JsonSerializer.Serialize(current.Snapshot.Report));
            var source = new PeriodSource(tenant, company, id, current.Snapshot.Sources);
            db.AddRange(submission, source);
            await PeriodProjectionWriter.Stage(db, submission, source, ct);
            await db.SaveChangesAsync(ct);
            return new PeriodResult(new(id, version), true);
        }, ct);
}
