using CraftOS.Context;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

public sealed partial class TimeCorrections
{
    private async Task<Guid> OpenReview(Guid tenant, Guid company, Guid reviewer, ModuleActor actor,
        bool decide, CancellationToken ct)
    {
        if (!CorrectionRules.Review(actor, decide)) throw Forbidden();
        var branch = await scope.Branch(tenant, company, reviewer, actor.UserId, actor.MembershipId, ct)
            ?? throw Forbidden();
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.branch_id', {branch.ToString()}, true),
                   set_config('craftos.operation', 'time_tracking.review', true)
            """, ct);
        return branch;
    }

    public Task<CorrectionQueue> Queue(Guid tenant, Guid company, Guid? after, CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (reviewer, actor) =>
        {
            const int size = 20;
            if (after == Guid.Empty) throw Invalid();
            var branch = await OpenReview(tenant, company, reviewer, actor, false, ct);
            var open = db.Pending(tenant, company).Where(c => c.BranchId == branch && c.EmployeeId != reviewer &&
                c.MembershipId != actor.MembershipId && c.ActorId != actor.UserId);
            if (after is Guid cursor) open = open.Where(c => c.Id.CompareTo(cursor) > 0);

            // Check current bindings before loading reasons. Never send skipped keys to the client.
            var candidates = open.OrderBy(c => c.Id).Select(c => new { c.Id, c.EmployeeId, c.ActorId, c.MembershipId });
            var eligible = new List<Guid>();
            var members = new Dictionary<(Guid Employee, Guid User, Guid Membership), bool>();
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
            var rows = await open.Where(c => ids.Contains(c.Id)).OrderBy(c => c.Id).ToArrayAsync(ct);
            return new CorrectionQueue(rows.Select(CorrectionRules.View).ToArray(),
                eligible.Count > size ? ids[^1] : null, CorrectionRules.Review(actor, true));
        }, ct);

    public Task<DecisionResult> Decide(Guid tenant, Guid company, Guid id, DecideCorrection input, CancellationToken ct) =>
        sheets.Scope(tenant, company, false, async (reviewer, actor) =>
        {
            if (id == Guid.Empty || input.RequestId == Guid.Empty) throw Invalid();
            var branch = await OpenReview(tenant, company, reviewer, actor, true, ct);
            var target = await db.Set<Correction>().AsNoTracking().Where(c => c.TenantId == tenant &&
                c.CompanyId == company && c.Id == id && c.BranchId == branch && c.EmployeeId != reviewer &&
                c.ActorId != actor.UserId && c.MembershipId != actor.MembershipId)
                .Select(c => new { c.EmployeeId, c.TimesheetId, c.ActorId, c.MembershipId })
                .SingleOrDefaultAsync(ct) ?? throw Missing();
            if (await scope.Branch(tenant, company, target.EmployeeId, target.ActorId, target.MembershipId, ct) != branch)
                throw Missing();

            // WithOwnMembership holds the shared tenant lock against role and company changes.
            // The shared staff lock protects both HR bindings. Check both again after waiting
            // for the applicant's recording, allocation or an earlier decision to commit.
            await db.LockPerson(tenant, company, target.EmployeeId, ct);
            if (await OpenReview(tenant, company, reviewer, actor, true, ct) != branch ||
                await scope.Branch(tenant, company, target.EmployeeId, target.ActorId, target.MembershipId, ct) != branch)
                throw Missing();
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.correction_id', {id.ToString()}, true),
                       set_config('craftos.timesheet_id', {target.TimesheetId.ToString()}, true),
                       set_config('craftos.operation', 'time_tracking.decide', true)
                """, ct);
            var request = await db.Set<Correction>().AsNoTracking().SingleOrDefaultAsync(c =>
                c.TenantId == tenant && c.CompanyId == company && c.Id == id && c.BranchId == branch, ct)
                ?? throw Missing();
            if (!CorrectionRules.Other(actor, reviewer, request)) throw Missing();
            var decisions = db.Set<CorrectionDecision>().AsNoTracking().Where(d => d.TenantId == tenant &&
                d.CompanyId == company && d.EmployeeId == target.EmployeeId && d.TimesheetId == target.TimesheetId);
            var previous = await decisions.SingleOrDefaultAsync(d => d.CorrectionId == id, ct);
            if (previous is not null)
            {
                if (previous.ReviewerId != reviewer || previous.ActorId != actor.UserId ||
                    previous.MembershipId != actor.MembershipId || previous.RequestId != input.RequestId ||
                    previous.Approved != input.Approved) throw Conflict();
                return new DecisionResult(new(id, previous.Approved), false);
            }
            if (await db.CorrectionWithdrawals(tenant, company).AnyAsync(w => w.CorrectionId == id, ct))
                throw Conflict();
            if (await decisions.LongCountAsync(d => d.Approved, ct) != request.BaseVersion) throw Conflict();
            if (input.Approved && await db.Set<CorrectionConflict>().AnyAsync(f =>
                f.TenantId == tenant && f.CompanyId == company && f.CorrectionId == id, ct)) throw Conflict();
            db.Add(new CorrectionDecision(tenant, company, target.EmployeeId, target.TimesheetId, id, branch,
                request.BaseVersion, reviewer, actor.UserId, actor.MembershipId, input.RequestId, DateTime.UtcNow,
                input.Approved));
            await db.SaveChangesAsync(ct);
            return new DecisionResult(new(id, input.Approved), true);
        }, ct);
}
