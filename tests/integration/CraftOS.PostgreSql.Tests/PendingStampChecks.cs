using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

// Real migrated tables, runtime role and transaction boundaries. The future
// terminal/mobile authentication and proof registry are synthetic fixtures.
internal static partial class PendingStampChecks
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed record Access(ModuleActor Actor, Guid Employee, Dictionary<Guid, Guid> Branches) :
        ITenantGate, IOwnTimeEmployee, ICorrectionScope
    {
        public Task<T> WithActor<T>(Guid tenant, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
            tenant == Actor.TenantId ? action(Actor) : throw ModuleException.Missing();
        public Task<Guid?> Resolve(Guid tenant, Guid company, CancellationToken ct) => Task.FromResult<Guid?>(Employee);
        public Task<Guid?> Branch(Guid tenant, Guid company, Guid employee, Guid user, Guid membership, CancellationToken ct) =>
            Task.FromResult<Guid?>(Branches.TryGetValue(employee, out var branch) ? branch : null);
    }

    private sealed class Authority : IStampAdmissionAuthority
    {
        internal readonly Guid Mobile = Guid.NewGuid(), Terminal = Guid.NewGuid(), Card = Guid.NewGuid();
        internal Guid[] Manifest = [];
        internal bool Revoked;
        internal long SourceRevision = 1, CardRevision = 1;
        internal int Checks, DenyAt = int.MaxValue;
        internal StampEvent At(StampAction action, DateTimeOffset at, bool terminal = false) =>
            new(Guid.NewGuid(), action, at, terminal ? StampChannel.StationaryNfc : StampChannel.Mobile,
                terminal ? Terminal : Mobile);
        public Task<StampAdmissionProof?> StationaryRegistration(StationaryEndProof proof, CancellationToken ct) =>
            Task.FromResult<StampAdmissionProof?>(Registration(proof.Workplace, StampChannel.StationaryNfc));

        public Task<StampAdmissionProof> Evidence(StampWorkplace workplace, StampEvent stamp, CancellationToken ct)
        {
            Assert.Equal(StampChannel.Mobile, stamp.Channel);
            return Task.FromResult(Registration(workplace, stamp.Channel));
        }

        private StampAdmissionProof Registration(StampWorkplace workplace, StampChannel channel)
        {
            var terminal = channel == StampChannel.StationaryNfc;
            Guid? card = terminal ? Card : null;
            var connection = new StampConnection(terminal ? Terminal : Mobile, channel, true,
                [new(workplace.Person, card, !Revoked)]);
            return new StampAdmissionProof(connection, SourceRevision, card, terminal ? CardRevision : null);
        }
        public Task<Guid[]> CompleteManifest(StampWorkplace workplace, Guid caseId, CancellationToken ct) =>
            Task.FromResult(Manifest);
        public Task CheckSession(CancellationToken ct)
        {
            if (Interlocked.Increment(ref Checks) == DenyAt) throw ModuleException.Forbidden();
            return Task.CompletedTask;
        }
    }

    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        var tenant = Guid.NewGuid();
        var company = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var branches = new Dictionary<Guid, Guid>();
        Access Member(params string[] rights) => new(new(tenant, Guid.NewGuid(), Guid.NewGuid(), false,
            new HashSet<string>(rights) { "timetracking.self.read" }, [new(company, "Prüfwerk")]),
            Guid.NewGuid(), branches);
        var employee = Member("timetracking.self.write", "timetracking.self.submit");
        var reviewer = Member("timetracking.periods.read", "timetracking.periods.decide");
        branches[employee.Employee] = branches[reviewer.Employee] = branch;
        var options = TimeTrackingDbContext.Configure(connectionString);
        await using var db = new TimeTrackingDbContext(options);
        await db.Database.OpenConnectionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        Assert.True(await db.Database.SqlQueryRaw<bool>("SELECT time_tracking.stamp_grants_ok() AS \"Value\"").SingleAsync(ct));
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM time_tracking.stamp_event").SingleAsync(ct));
        var own = new OwnTimesheets(db, employee, employee);
        var clock = new Clock(new(2027, 2, 1, 0, 0, 0, TimeSpan.FromHours(1)));
        var periods = new TimePeriods(db, own, employee, clock);
        var reviews = new TimePeriods(db, new OwnTimesheets(db, reviewer, reviewer), reviewer, clock);
        var authority = new Authority();
        var journal = new PendingStampJournal(db, own, employee, authority);
        var midnight = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.FromHours(1));
        var @case = Guid.NewGuid();
        var end = authority.At(StampAction.End, midnight, true);
        var start = authority.At(StampAction.Start, midnight.AddMinutes(-135));
        var pause = authority.At(StampAction.Pause, midnight.AddMinutes(-45));
        var resume = authority.At(StampAction.Resume, midnight.AddMinutes(-30));
        authority.Manifest = [start.Id, pause.Id, resume.Id, end.Id];

        // A differently scoped caller cannot read this evidence without the
        // existing personnel transaction. Actual "end first" must not create time.
        await using var competingDb = new TimeTrackingDbContext(options);
        await competingDb.Database.OpenConnectionAsync(ct);
        await competingDb.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        var competing = new PendingStampJournal(competingDb, new OwnTimesheets(competingDb, employee, employee), employee, authority);
        // No caller of the general journal may provide its own stationary
        // action or time, even with otherwise valid synthetic registration.
        foreach (var action in Enum.GetValues<StampAction>())
            await Refused(Failure.Forbidden, () =>
                journal.Admit(tenant, company, @case, end with { Action = action }, ct));

        await Refused(Failure.Forbidden, () =>
            journal.Admit(tenant, company, @case, end with { Channel = (StampChannel)0 }, ct));

        SimulatedStampReader Station(Guid id, Guid eventId) => new(new(Guid.Empty, Guid.NewGuid(), eventId, id,
            new(new(tenant, company, employee.Employee), branches[employee.Employee]), employee.Actor.UserId,
            employee.Actor.MembershipId, authority.Terminal, authority.SourceRevision, authority.Card, authority.CardRevision));

        using var initial = Station(@case, end.Id);
        var initialClock = new EndClock(end.At.ToUniversalTime());
        Task<StationaryEndReceipt> Receive(PendingStampJournal source) =>
            source.StationaryEnds(initial, initialClock).Receive(tenant, company, initial.Current.EventId, initial.Tap(), ct);
        var admissions = await Task.WhenAll(Receive(journal), Receive(competing));
        Assert.Single(admissions, receipt => receipt.Created);
        Assert.Single(admissions, receipt => !receipt.Created);
        Assert.Equal(new StationaryEndReceipt(end.Id, end.At.ToUniversalTime(), false), await Receive(journal));
        await Refused(Failure.Forbidden, () => journal.Admit(tenant, company, @case, end, ct));
        // Test actual RLS inserts while the case is still OPEN, so rejection
        // cannot be explained by the later completion guard.
        Task BadEvent(Guid caseId, Guid eventBranch, Guid user, Guid member, Guid currentBranch) =>
            RawRefused(db, tenant, company, employee.Employee, user, member, currentBranch, $"""
                INSERT INTO time_tracking.stamp_event(tenant_id,company_id,employee_id,case_id,branch_id,id,
                    action,utc_ticks,channel,source_id,source_revision,card_assignment_id,card_revision)
                VALUES ({tenant},{company},{employee.Employee},{caseId},{eventBranch},{Guid.NewGuid()},
                    4,{end.At.UtcTicks},2,{authority.Terminal},1,{authority.Card},1)
                """, ct);
        await BadEvent(@case, branch, Guid.NewGuid(), employee.Actor.MembershipId, branch);
        await BadEvent(@case, branch, employee.Actor.UserId, Guid.NewGuid(), branch);
        var wrongBranch = Guid.NewGuid();
        await BadEvent(@case, wrongBranch, employee.Actor.UserId, employee.Actor.MembershipId, wrongBranch);
        await BadEvent(Guid.NewGuid(), branch, employee.Actor.UserId, employee.Actor.MembershipId, branch);
        Task BadCase(Guid headerBranch, Guid user, Guid member) =>
            RawRefused(db, tenant, company, employee.Employee, employee.Actor.UserId, employee.Actor.MembershipId, branch, $"""
                INSERT INTO time_tracking.stamp_case(tenant_id,company_id,employee_id,id,branch_id,actor_id,membership_id)
                VALUES ({tenant},{company},{employee.Employee},{Guid.NewGuid()},{headerBranch},{user},{member})
                """, ct);
        await BadCase(branch, Guid.NewGuid(), employee.Actor.MembershipId);
        await BadCase(branch, employee.Actor.UserId, Guid.NewGuid());
        await BadCase(wrongBranch, employee.Actor.UserId, employee.Actor.MembershipId);
        authority.Revoked = true;
        await Refused(Failure.Forbidden, () => Receive(journal));
        authority.Revoked = false;
        authority.SourceRevision++;
        initial.Current = initial.Current with { TerminalRevision = authority.SourceRevision };
        await Refused(Failure.Conflict, () => Receive(journal));
        authority.SourceRevision--;
        Assert.Equal(1, initialClock.Reads);
        var dec = await periods.Read(tenant, company, "2026-12", ct);
        Assert.Equal("Stamp", dec.Blocked);
        Assert.Null(dec.Preview);
        Assert.Empty(dec.Current.Intervals);
        Assert.Equal("Empty", (await periods.Read(tenant, company, "2027-01", ct)).Blocked);
        await Refused(Failure.Conflict, () => journal.Reconcile(tenant, company, @case, Guid.NewGuid(), ct));
        Assert.True(await journal.Admit(tenant, company, @case, start, ct));
        await Refused(Failure.Conflict, () => journal.Reconcile(tenant, company, @case, Guid.NewGuid(), ct));
        Assert.True(await journal.Admit(tenant, company, @case, resume, ct));
        Assert.True(await journal.Admit(tenant, company, @case, pause, ct));
        await Refused(Failure.Conflict, () => journal.Admit(tenant, company, Guid.NewGuid(), pause, ct));

        var request = Guid.NewGuid();
        authority.DenyAt = authority.Checks + 2;
        await Refused(Failure.Forbidden, () => journal.Reconcile(tenant, company, @case, request, ct));
        authority.DenyAt = int.MaxValue;
        Assert.Empty((await periods.Read(tenant, company, "2026-12", ct)).Current.Intervals);
        Assert.Equal("Stamp", (await periods.Read(tenant, company, "2026-12", ct)).Blocked);
        var receipts = await Task.WhenAll(journal.Reconcile(tenant, company, @case, request, ct),
            competing.Reconcile(tenant, company, @case, request, ct));
        var receipt = receipts[0];
        Assert.Equal(receipt, receipts[1]);
        Assert.NotNull(receipt.ShiftId);
        // Same actor, membership, branch and scope, but no new event may be
        // appended through the raw runtime role once the case is closed.
        await BadEvent(@case, branch, employee.Actor.UserId, employee.Actor.MembershipId, branch);
        Assert.Equal(receipt, await journal.Reconcile(tenant, company, @case, request, ct));
        await Refused(Failure.Conflict, () => journal.Reconcile(tenant, company, @case, Guid.NewGuid(), ct));
        var sheet = await own.Read(tenant, company, receipt.ShiftId!.Value, ct);
        Assert.Equal("72000000000", sheet.TotalsTicks.Work);
        Assert.Equal("9000000000", sheet.TotalsTicks.Break);
        dec = await periods.Read(tenant, company, "2026-12", ct);
        Assert.Null(dec.Blocked);
        Assert.NotNull(dec.Preview);
        Assert.Equal("72000000000", dec.Current.TotalsTicks.Work);
        Assert.Equal("9000000000", dec.Current.TotalsTicks.Break);
        Assert.Equal("Empty", (await periods.Read(tenant, company, "2027-01", ct)).Blocked);

        var submitted = await periods.Submit(tenant, company, dec.Month, new(Guid.NewGuid(), dec.Preview), ct);
        await reviews.Decide(tenant, company, submitted.Receipt.Id, new(Guid.NewGuid(), true), ct);
        var original = Assert.Single((await periods.Read(tenant, company, dec.Month, ct)).Items);
        Assert.True(original.Decision!.Approved);

        // A second candidate in the approved month cannot alter that version.
        var late = Guid.NewGuid();
        start = authority.At(StampAction.Start, midnight.AddDays(-2));
        end = authority.At(StampAction.End, start.At.AddMinutes(10), true);
        authority.Manifest = [start.Id, end.Id];
        await journal.Admit(tenant, company, late, start, ct);
        using var lateReader = Station(late, end.Id);
        Assert.True((await journal.StationaryEnds(lateReader, new Clock(end.At.ToUniversalTime()))
            .Receive(tenant, company, end.Id, lateReader.Tap(), ct)).Created);
        await Refused(Failure.Conflict, () => journal.Reconcile(tenant, company, late, Guid.NewGuid(), ct));
        var blocked = await periods.Read(tenant, company, dec.Month, ct);
        Assert.Equal("Stamp", blocked.Blocked);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(original), System.Text.Json.JsonSerializer.Serialize(Assert.Single(blocked.Items)));
        branches[employee.Employee] = Guid.NewGuid();
        await Refused(Failure.NotFound, () => journal.Reconcile(tenant, company, late, Guid.NewGuid(), ct));
        var withdrawal = Guid.NewGuid();
        var removed = await journal.Withdraw(tenant, company, late, withdrawal, ct);
        Assert.Null(removed.ShiftId);
        Assert.Equal(removed, await journal.Withdraw(tenant, company, late, withdrawal, ct));
        var unchanged = await periods.Read(tenant, company, dec.Month, ct);
        Assert.Equal("Unchanged", unchanged.Blocked);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(original), System.Text.Json.JsonSerializer.Serialize(Assert.Single(unchanged.Items)));

        // Admission also invalidates a previously submitted, still-open month.
        await own.Record(tenant, company, new(Guid.NewGuid(), "2027-01-02T08:00:00+01:00",
            "2027-01-02T08:01:00+01:00", [new("Work", "2027-01-02T08:00:00+01:00",
                "2027-01-02T08:01:00+01:00")]), ct);
        branches[reviewer.Employee] = branches[employee.Employee];
        var jan = await periods.Read(tenant, company, "2027-01", ct);
        Assert.NotNull(jan.Preview);
        var open = await periods.Submit(tenant, company, jan.Month, new(Guid.NewGuid(), jan.Preview), ct);
        var last = Guid.NewGuid();
        end = authority.At(StampAction.End, midnight.AddDays(2), true);
        using var reader = Station(last, end.Id);
        var endClock = new EndClock(end.At.ToUniversalTime());
        var station = journal.StationaryEnds(reader, endClock);
        // The insert has already invalidated an open submission when the
        // registration is withdrawn. Both changes must roll back together.
        await Refused(Failure.Forbidden, () => station.Receive(tenant, company, end.Id,
            reader.Tap(beforeRecheck: () =>
            {
                authority.Revoked = true;
                return Task.CompletedTask;
            }), ct));
        Assert.True(authority.Revoked);
        authority.Revoked = false;
        var rolledBack = await periods.Read(tenant, company, jan.Month, ct);
        Assert.Equal("Pending", rolledBack.Blocked);
        Assert.False(Assert.Single(rolledBack.Items).Submission.Stale);
        Assert.Equal(open.Receipt.Id, Assert.Single(rolledBack.Items).Submission.Id);
        var admitted = await station.Receive(tenant, company, end.Id, reader.Tap(), ct);
        Assert.Equal(new StationaryEndReceipt(end.Id, end.At.ToUniversalTime(), true), admitted);
        var stale = await periods.Read(tenant, company, jan.Month, ct);
        Assert.Equal("Stamp", stale.Blocked);
        Assert.True(Assert.Single(stale.Items).Submission.Stale);
        await Refused(Failure.Conflict, () => reviews.Decide(tenant, company, open.Receipt.Id, new(Guid.NewGuid(), true), ct));
        await VerifyWithdrawnEnd(journal, competing, reader, authority, endClock, admitted, ct);
        var afterWithdrawal = await periods.Read(tenant, company, jan.Month, ct);
        Assert.Equal("Pending", afterWithdrawal.Blocked);
        Assert.Null(afterWithdrawal.Preview);
        Assert.True(Assert.Single(afterWithdrawal.Items).Submission.Stale);
        Assert.Equal(open.Receipt.Id, Assert.Single(afterWithdrawal.Items).Submission.Id);
        Assert.Single(afterWithdrawal.Current.Intervals);

        // The reused request ID is a database uniqueness violation after the
        // attempted time insert; RunScoped must roll back the whole transaction
        // and expose Conflict, not a provider exception or duplicate timesheet.
        var reused = Guid.NewGuid();
        start = authority.At(StampAction.Start, midnight.AddDays(5));
        end = authority.At(StampAction.End, start.At.AddMinutes(10), true);
        authority.Manifest = [start.Id, end.Id];
        await journal.Admit(tenant, company, reused, start, ct);
        using var reusedReader = Station(reused, end.Id);
        Assert.True((await journal.StationaryEnds(reusedReader, new Clock(end.At.ToUniversalTime()))
            .Receive(tenant, company, end.Id, reusedReader.Tap(), ct)).Created);
        await Refused(Failure.Conflict, () => journal.Reconcile(tenant, company, reused, request, ct));
        Assert.Single((await periods.Read(tenant, company, "2027-01", ct)).Current.Intervals);
        Assert.Equal("Stamp", (await periods.Read(tenant, company, "2027-01", ct)).Blocked);
        await Refused(Failure.Conflict, () => journal.Withdraw(tenant, company, reused, request, ct));
        var lastReceipt = await journal.Withdraw(tenant, company, reused, Guid.NewGuid(), ct);
        Assert.Null(lastReceipt.ShiftId);

        // Runtime privileges are append-only and the unscoped connection sees
        // no rows. Inspect only from the isolated fixture's bootstrap role.
        await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("DELETE FROM time_tracking.stamp_event", ct));
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM time_tracking.stamp_event").SingleAsync(ct));
        await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        Assert.Equal(9, await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM time_tracking.stamp_event WHERE tenant_id={tenant}").SingleAsync(ct));
        Assert.Equal(4, await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM time_tracking.stamp_resolution WHERE tenant_id={tenant}").SingleAsync(ct));
        Assert.Equal(2, await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM time_tracking.timesheet WHERE tenant_id={tenant}").SingleAsync(ct));
        Assert.Equal(4, await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM time_tracking.stamp_case WHERE tenant_id={tenant}").SingleAsync(ct));
        await VerifyPolicyDrift(db, ct);
        await VerifyPlannedMobileSequence(db, connectionString, ct);
        await VerifyStationaryEnd(db, connectionString, startReceived: false, ct);
        await VerifyStationaryEnd(db, connectionString, startReceived: true, ct);
    }

    private static async Task RawRefused(TimeTrackingDbContext db, Guid tenant, Guid company,
        Guid employee, Guid actor, Guid member, Guid branch, FormattableString insert, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.tenant_id',{tenant.ToString()},true),
                   set_config('craftos.company_id',{company.ToString()},true),
                   set_config('craftos.employee_id',{employee.ToString()},true),
                   set_config('craftos.actor_id',{actor.ToString()},true),
                   set_config('craftos.membership_id',{member.ToString()},true),
                   set_config('craftos.branch_id',{branch.ToString()},true),
                   set_config('craftos.operation','time_tracking.stamp',true)
            """, ct);
        var failure = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync(insert, ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, failure.SqlState);
        await tx.RollbackAsync(ct);
    }

    private static async Task VerifyPolicyDrift(TimeTrackingDbContext db, CancellationToken ct)
    {
        // Each mutation is in a disposable owner transaction. The runtime
        // readiness function must reject the changed catalog and accept the
        // original after rollback; no altered policy survives the test.
        string[] mutations =
        [
            "ALTER POLICY own_stamp_read ON time_tracking.stamp_event USING (true)",
            "ALTER POLICY own_stamp_append ON time_tracking.stamp_resolution WITH CHECK (true)",
            "ALTER POLICY own_stamp_read ON time_tracking.stamp_case TO PUBLIC",
            "DROP POLICY stamp_case_actor ON time_tracking.stamp_case; CREATE POLICY stamp_case_actor ON time_tracking.stamp_case AS PERMISSIVE FOR INSERT TO craftos_host_runtime WITH CHECK (true)",
            "DROP POLICY own_stamp_read ON time_tracking.stamp_event; CREATE POLICY own_stamp_read ON time_tracking.stamp_event FOR INSERT TO craftos_host_runtime WITH CHECK (true)",
            "DROP POLICY own_stamp_read ON time_tracking.stamp_resolution",
            "CREATE POLICY extra_stamp_read ON time_tracking.stamp_case FOR SELECT TO craftos_host_runtime USING (false)",
            "ALTER TABLE time_tracking.stamp_event NO FORCE ROW LEVEL SECURITY"
        ];
        foreach (var mutation in mutations)
        {
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await db.Database.ExecuteSqlRawAsync("SET LOCAL ROLE craftos_time_tracking_owner", ct);
                await db.Database.ExecuteSqlRawAsync(mutation, ct);
                await db.Database.ExecuteSqlRawAsync("SET LOCAL ROLE craftos_host_runtime", ct);
                Assert.False(await db.Database.SqlQueryRaw<bool>("SELECT time_tracking.stamp_grants_ok() AS \"Value\"").SingleAsync(ct));
                await tx.RollbackAsync(ct);
            }
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            try
            {
                Assert.True(await db.Database.SqlQueryRaw<bool>("SELECT time_tracking.stamp_grants_ok() AS \"Value\"").SingleAsync(ct));
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            }
        }
    }

    private static async Task Refused(Failure failure, Func<Task> action) =>
        Assert.Equal(failure, (await Assert.ThrowsAsync<ModuleException>(action)).Failure);
}
