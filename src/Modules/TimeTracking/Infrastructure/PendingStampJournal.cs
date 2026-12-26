using CraftOS.Context;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.TimeTracking;

// Internal, deliberately unregistered. A future host adapter must establish
// the actual personal/terminal authentication, branch and registered-card
// revisions. No HTTP body may construct this proof or declare completeness.
internal sealed record StampAdmissionProof(StampConnection Connection, long SourceRevision,
    Guid? CardAssignmentId, long? CardRevision);

internal interface IStampAdmissionAuthority
{
    Task<StampAdmissionProof> Evidence(StampWorkplace workplace, StampEvent stamp, CancellationToken ct);
    // Resolve and hold the live registration before looking up any journal
    // history. No client time, fabricated event, or prior receipt is needed.
    Task<StampAdmissionProof?> StationaryRegistration(StationaryEndProof proof, CancellationToken ct);
    Task<Guid[]> CompleteManifest(StampWorkplace workplace, Guid caseId, CancellationToken ct);
    Task CheckSession(CancellationToken ct);
}

internal sealed record StampJournalReceipt(Guid ReceiptId, Guid? ShiftId);

internal sealed partial class PendingStampJournal(TimeTrackingDbContext db, OwnTimesheets sheets,
    ICorrectionScope scope, IStampAdmissionAuthority authority)
{
    private sealed record Case(Guid Branch, Guid Actor, Guid Member);
    private sealed record EventRow(Guid Id, int Action, long Ticks, int Channel, Guid Source,
        long SourceRevision, Guid? Card, long? CardRevision)
    {
        internal StampEvent Event => new(Id, (StampAction)Action, new DateTimeOffset(Ticks, TimeSpan.Zero),
            (StampChannel)Channel, Source);
    }
    private sealed record Resolution(Guid Request, Guid Receipt, Guid? Shift, Guid[]? Manifest);

    private Task SetOperation(string operation, CancellationToken ct) => db.Database.ExecuteSqlAsync(
        $"SELECT set_config('craftos.operation',{operation},true)", ct);

    // Reuse the existing personal write transaction, personnel and exclusive
    // person locks. Terminal-as-its-own-principal admission is not wired here.
    private Task<T> Within<T>(Guid tenant, Guid company, Func<StampWorkplace, ModuleActor, Task<T>> action,
        CancellationToken ct) =>
        sheets.Scope(tenant, company, true, async (employee, actor) =>
        {
            await authority.CheckSession(ct);
            var branch = await scope.Branch(tenant, company, employee, actor.UserId, actor.MembershipId, ct)
                ?? throw Forbidden();
            if (branch == Guid.Empty) throw Forbidden();
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.branch_id',{branch.ToString()},true),
                       set_config('craftos.operation','time_tracking.stamp',true)
                """, ct);
            var workplace = new StampWorkplace(new(tenant, company, employee), branch);
            var result = await action(workplace, actor);
            await authority.CheckSession(ct);
            return result;
        }, ct);

    private Task<Case?> FindCase(StampWorkplace w, Guid id, CancellationToken ct) =>
        db.Database.SqlQuery<Case>($"""
            SELECT branch_id AS "Branch",actor_id AS "Actor",membership_id AS "Member"
            FROM time_tracking.stamp_case WHERE tenant_id={w.Person.TenantId} AND company_id={w.Person.CompanyId}
                AND employee_id={w.Person.EmployeeId} AND id={id}
            """).SingleOrDefaultAsync(ct);

    private static void CheckCase(StampWorkplace w, ModuleActor actor, Case row)
    {
        if (row.Branch != w.BranchId || row.Actor != actor.UserId || row.Member != actor.MembershipId)
            throw Missing();
    }

    private Task<EventRow[]> Events(StampWorkplace w, Guid id, CancellationToken ct) =>
        db.Database.SqlQuery<EventRow>($"""
            SELECT id AS "Id",action AS "Action",utc_ticks AS "Ticks",channel AS "Channel",
                source_id AS "Source",source_revision AS "SourceRevision",
                card_assignment_id AS "Card",card_revision AS "CardRevision"
            FROM time_tracking.stamp_event WHERE tenant_id={w.Person.TenantId} AND company_id={w.Person.CompanyId}
                AND employee_id={w.Person.EmployeeId} AND case_id={id}
            ORDER BY utc_ticks,id
            """).ToArrayAsync(ct);

    private Task<Resolution?> Resolved(StampWorkplace w, Guid id, CancellationToken ct) =>
        db.Database.SqlQuery<Resolution>($"""
            SELECT request_id AS "Request",receipt_id AS "Receipt",shift_id AS "Shift",manifest AS "Manifest"
            FROM time_tracking.stamp_resolution WHERE tenant_id={w.Person.TenantId} AND company_id={w.Person.CompanyId}
                AND employee_id={w.Person.EmployeeId} AND case_id={id}
            """).SingleOrDefaultAsync(ct);

    private static PendingStampedShift Replay(StampWorkplace w, EventRow[] rows)
    {
        var pending = new PendingStampedShift(w);
        foreach (var row in rows)
            pending = pending.Admit(w, row.Event, new(row.Source, (StampChannel)row.Channel, true,
                [new(w.Person, row.Card, true)]), row.Card);
        return pending;
    }

    internal Task<bool> Admit(Guid tenant, Guid company, Guid caseId, StampEvent stamp, CancellationToken ct) =>
        Within(tenant, company, async (w, actor) =>
        {
            if (caseId == Guid.Empty) throw Invalid();
            // Stationary actions, including replays, require the dedicated
            // verifier and the server clock. No other channel may enter here.
            if (stamp.Channel != StampChannel.Mobile) throw Forbidden();
            var proof = await authority.Evidence(w, stamp, ct);
            return await AdmitLocked(w, actor, caseId, stamp, proof, ct);
        }, ct);

    private sealed record CaseState(Case? Header, EventRow[] Events);

    private async Task<CaseState> LoadCase(StampWorkplace w, ModuleActor actor, Guid caseId, CancellationToken ct)
    {
        var row = await FindCase(w, caseId, ct);
        if (row is not null) CheckCase(w, actor, row);
        return new(row, await Events(w, caseId, ct));
    }

    private async Task<bool> AdmitLocked(StampWorkplace w, ModuleActor actor, Guid caseId, StampEvent stamp,
        StampAdmissionProof proof, CancellationToken ct, CaseState? loaded = null)
    {
        var tenant = w.Person.TenantId;
        var company = w.Person.CompanyId;
        if (proof.SourceRevision <= 0 ||
            (stamp.Channel == StampChannel.StationaryNfc
                ? proof.CardAssignmentId is null || proof.CardRevision is null or <= 0
                : proof.CardAssignmentId is not null || proof.CardRevision is not null))
            throw Forbidden();
        // Always validate even a duplicate under the current authority.
        var (row, events) = loaded ?? await LoadCase(w, actor, caseId, ct);
        var pending = Replay(w, events);
        PendingStampedShift updated;
        try { updated = pending.Admit(w, stamp, proof.Connection, proof.CardAssignmentId); }
        catch (ArgumentException) { throw Forbidden(); }
        catch (InvalidOperationException) { throw Conflict(); }
        if (ReferenceEquals(updated, pending))
        {
            var old = events.Single(e => e.Id == stamp.Id);
            if (old.SourceRevision != proof.SourceRevision || old.CardRevision != proof.CardRevision)
                throw Conflict();
            return false;
        }
        if (await Resolved(w, caseId, ct) is not null) throw Conflict();
        if (row is null)
        {
            var count = await db.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM time_tracking.stamp_case c
                WHERE c.tenant_id={tenant} AND c.company_id={company} AND c.employee_id={w.Person.EmployeeId}
                    AND NOT EXISTS (SELECT 1 FROM time_tracking.stamp_resolution r
                    WHERE r.tenant_id=c.tenant_id AND r.company_id=c.company_id
                        AND r.employee_id=c.employee_id AND r.case_id=c.id)
                """).SingleAsync(ct);
            if (count >= 16) throw Conflict();
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO time_tracking.stamp_case(tenant_id,company_id,employee_id,id,branch_id,actor_id,membership_id)
                VALUES ({tenant},{company},{w.Person.EmployeeId},{caseId},{w.BranchId},{actor.UserId},{actor.MembershipId})
                """, ct);
        }
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO time_tracking.stamp_event(tenant_id,company_id,employee_id,case_id,branch_id,id,
                action,utc_ticks,channel,source_id,source_revision,card_assignment_id,card_revision)
            VALUES ({tenant},{company},{w.Person.EmployeeId},{caseId},{w.BranchId},{stamp.Id},
                {(int)stamp.Action},{stamp.At.UtcTicks},{(int)stamp.Channel},{stamp.ConnectionId},{proof.SourceRevision},
                {proof.CardAssignmentId},{proof.CardRevision})
            """, ct);
        // Existing new-month submissions must also become stale under the
        // same person lock, even when the start or end is still unknown.
        var key = new TimesheetKey(tenant, company, w.Person.EmployeeId, caseId);
        var (start, end) = PendingBounds(updated.Events);
        await db.InvalidatePeriods(key, start, end, ct);
        return true;
    }

    internal Task<StampJournalReceipt> Reconcile(Guid tenant, Guid company, Guid caseId, Guid request,
        CancellationToken ct) => Within(tenant, company, async (w, actor) =>
    {
        if (caseId == Guid.Empty || request == Guid.Empty) throw Invalid();
        CheckCase(w, actor, await FindCase(w, caseId, ct) ?? throw Missing());
        if (await Resolved(w, caseId, ct) is { } prior)
        {
            if (prior.Request != request || prior.Shift is null) throw Conflict();
            return new StampJournalReceipt(prior.Receipt, prior.Shift);
        }
        var events = await Events(w, caseId, ct);
        var pending = Replay(w, events);
        var manifest = (await authority.CompleteManifest(w, caseId, ct)).ToArray();
        await SetOperation("time_tracking.period_self", ct);
        var months = await db.Periods(tenant, company).Where(p => p.EmployeeId == w.Person.EmployeeId &&
            db.Set<PeriodDecision>().Any(d => d.TenantId == tenant && d.CompanyId == company &&
                d.PeriodId == p.Id && d.Approved)).Select(p => p.Month).Distinct().ToArrayAsync(ct);
        var approved = months.Select(m => DateOnly.ParseExact(m + "-01", "yyyy-MM-dd",
            System.Globalization.CultureInfo.InvariantCulture)).ToHashSet();
        ResolvedStampedShift candidate;
        try { candidate = pending.Reconcile(w, manifest, approved); }
        catch (ArgumentException) { throw Conflict(); }
        catch (InvalidOperationException) { throw Conflict(); }
        await SetOperation("time_tracking.record", ct);
        var shift = candidate.Shift;
        if (await db.Windows(tenant, company, w.Person.EmployeeId).AnyAsync(s =>
            s.StartUtcTicks < shift.End.UtcTicks && shift.Start.UtcTicks < s.EndUtcTicks, ct)) throw Conflict();
        var key = new TimesheetKey(tenant, company, w.Person.EmployeeId, Guid.CreateVersion7());
        var recording = new RecordedShift(key, shift.Start, shift.End, shift.Intervals);
        // Keep the new timesheet and its receipt in the same outer transaction.
        await db.AppendAsync(recording, ct, key.Id);
        await db.Invalidate(key, recording, ct);
        await db.InvalidatePeriods(key, shift.Start.UtcTicks, shift.End.UtcTicks, ct);
        return await Complete(w, caseId, request, key.Id, manifest, ct);
    }, ct);

    internal Task<StampJournalReceipt> Withdraw(Guid tenant, Guid company, Guid caseId, Guid request,
        CancellationToken ct) => Within(tenant, company, async (w, actor) =>
    {
        if (caseId == Guid.Empty || request == Guid.Empty) throw Invalid();

        var row = await FindCase(w, caseId, ct) ?? throw Missing();
        // Like an own pending correction, a historical case may be withdrawn
        // after transfer by the same active person/account/membership only.
        // This does not reopen it or authorize a time write in either branch.
        if (row.Actor != actor.UserId || row.Member != actor.MembershipId) throw Missing();
        if (await Resolved(w, caseId, ct) is { } previous)
        {
            if (previous.Request != request || previous.Shift is not null) throw Conflict();
            return new StampJournalReceipt(previous.Receipt, null);
        }
        return await Complete(w with { BranchId = row.Branch }, caseId, request, null, null, ct);
    }, ct);

    private async Task<StampJournalReceipt> Complete(StampWorkplace w, Guid caseId, Guid request,
        Guid? shift, Guid[]? manifest, CancellationToken ct)
    {
        await SetOperation("time_tracking.stamp", ct);
        var receipt = Guid.CreateVersion7();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO time_tracking.stamp_resolution(tenant_id,company_id,employee_id,case_id,branch_id,
                request_id,receipt_id,shift_id,manifest)
            VALUES ({w.Person.TenantId},{w.Person.CompanyId},{w.Person.EmployeeId},{caseId},{w.BranchId},
                {request},{receipt},{shift},{manifest})
            """, ct);
        return new(receipt, shift);
    }

    internal static (long Start, long End) PendingBounds(IReadOnlyList<StampEvent> events)
    {
        var starts = events.Where(e => e.Action == StampAction.Start).Take(2).ToArray();
        var ends = events.Where(e => e.Action == StampAction.End).Take(2).ToArray();
        if (starts.Length > 1 || ends.Length > 1 ||
            starts.Length == 1 && ends.Length == 1 && starts[0].At >= ends[0].At ||
            starts.Length == 1 && events.Any(e => e.At < starts[0].At) ||
            ends.Length == 1 && events.Any(e => e.At > ends[0].At))
            return (0, DateTimeOffset.MaxValue.UtcTicks);
        return (starts.Length == 0 ? 0 : starts[0].At.UtcTicks,
            ends.Length == 0 ? DateTimeOffset.MaxValue.UtcTicks : ends[0].At.UtcTicks);
    }
}
