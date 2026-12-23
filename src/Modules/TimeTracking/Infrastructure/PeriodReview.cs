using CraftOS.Context;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

public sealed partial class TimePeriods
{
    private async Task<Guid> OpenReview(Guid tenant, Guid company, Guid reviewer, ModuleActor actor,
        bool decide, CancellationToken ct)
    {
        if (!PeriodRules.Review(actor, decide)) throw Forbidden();
        var branch = await scope.Branch(tenant, company, reviewer, actor.UserId, actor.MembershipId, ct)
            ?? throw Forbidden();
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.branch_id', {branch.ToString()}, true),
                   set_config('craftos.operation', 'time_tracking.period_review', true)
            """, ct);
        return branch;
    }

    private static IQueryable<PeriodSubmission> Others(IQueryable<PeriodSubmission> rows, Guid branch,
        Guid reviewer, ModuleActor actor) => rows.Where(p =>
            p.BranchId == branch && p.EmployeeId != reviewer &&
            p.ActorId != actor.UserId && p.MembershipId != actor.MembershipId);

    public Task<PeriodQueue> Queue(Guid tenant, Guid company, Guid? after, CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (reviewer, actor) =>
        {
            const int size = 20;
            if (after == Guid.Empty) throw Invalid();
            var branch = await OpenReview(tenant, company, reviewer, actor, false, ct);
            var open = Others(db.OpenPeriods(tenant, company), branch, reviewer, actor);
            if (after is Guid cursor) open = open.Where(p => p.Id.CompareTo(cursor) > 0);

            var eligible = new List<Guid>();
            var members = new Dictionary<(Guid Employee, Guid User, Guid Membership), bool>();
            var candidates = open.OrderBy(p => p.Id).Select(p => new { p.Id, p.EmployeeId, p.ActorId, p.MembershipId });
            await foreach (var row in candidates.AsAsyncEnumerable().WithCancellation(ct))
            {
                var key = (row.EmployeeId, row.ActorId, row.MembershipId);
                if (!members.TryGetValue(key, out var matches))
                {
                    matches = await scope.Branch(tenant, company, row.EmployeeId, row.ActorId, row.MembershipId, ct) == branch;
                    members.Add(key, matches);
                }
                if (matches) eligible.Add(row.Id);
                if (eligible.Count > size) break;
            }

            var ids = eligible.Take(size).ToArray();
            var conflicts = db.PeriodConflicts(tenant, company);
            var rows = await open.Where(p => ids.Contains(p.Id)).OrderBy(p => p.Id)
                .Select(p => new { Submission = p, Stale = conflicts.Any(f => f.PeriodId == p.Id) }).ToArrayAsync(ct);
            return new PeriodQueue(rows.Select(r => View(r.Submission, r.Stale)).ToArray(),
                eligible.Count > size ? ids[^1] : null, PeriodRules.Review(actor, true));
        }, ct);

    public Task<DecisionResult> Decide(Guid tenant, Guid company, Guid id, DecidePeriod input, CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (reviewer, actor) =>
        {
            if (id == Guid.Empty || input.RequestId == Guid.Empty) throw Invalid();
            var branch = await OpenReview(tenant, company, reviewer, actor, true, ct);
            var target = await Others(db.Periods(tenant, company), branch, reviewer, actor)
                .Where(p => p.Id == id).Select(p => new { p.EmployeeId, p.ActorId, p.MembershipId })
                .SingleOrDefaultAsync(ct) ?? throw Missing();

            // Tenant and staff locks stabilize rights and assignments. After a competing
            // writer, check both bindings and read the decision/conflict in fresh statements.
            await db.LockPerson(tenant, company, target.EmployeeId, ct);
            if (await OpenReview(tenant, company, reviewer, actor, true, ct) != branch ||
                await scope.Branch(tenant, company, target.EmployeeId, target.ActorId, target.MembershipId, ct) != branch)
                throw Missing();
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.period_id', {id.ToString()}, true),
                       set_config('craftos.operation', 'time_tracking.period_decide', true)
                """, ct);
            var previous = await db.Set<PeriodDecision>().AsNoTracking().SingleOrDefaultAsync(d =>
                d.TenantId == tenant && d.CompanyId == company && d.PeriodId == id, ct);
            if (previous is not null)
            {
                if (previous.ReviewerId != reviewer || previous.ActorId != actor.UserId ||
                    previous.MembershipId != actor.MembershipId || previous.RequestId != input.RequestId ||
                    previous.Approved != input.Approved) throw Conflict();
                return new DecisionResult(new(id, previous.Approved), false);
            }
            if (await db.Withdrawals(tenant, company).AnyAsync(w => w.PeriodId == id, ct)) throw Conflict();
            if (input.Approved && await db.PeriodConflicts(tenant, company).AnyAsync(f => f.PeriodId == id, ct))
                throw Conflict();
            var decision = new PeriodDecision(tenant, company, id, reviewer, actor.UserId, actor.MembershipId,
                input.RequestId, clock.GetUtcNow().UtcDateTime, input.Approved);
            db.Add(decision);
            if (decision.Approved)
            {
                var submission = await db.Periods(tenant, company).SingleAsync(p => p.Id == id, ct);
                PeriodProjectionWriter.Enqueue(db, submission, decision);
            }
            await db.SaveChangesAsync(ct);
            return new DecisionResult(new(id, input.Approved), true);
        }, ct);
}
