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
internal static class PendingStampChecks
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
        internal long SourceRevision = 1;
        internal int Checks, DenyAt = int.MaxValue;
        internal StampEvent At(StampAction action, DateTimeOffset at, bool terminal = false) =>
            new(Guid.NewGuid(), action, at, terminal ? StampChannel.StationaryNfc : StampChannel.Mobile,
                terminal ? Terminal : Mobile);
        public Task<StampAdmissionProof> Evidence(StampWorkplace workplace, StampEvent stamp, CancellationToken ct)
        {
            var terminal = stamp.Channel == StampChannel.StationaryNfc;
            Guid? card = terminal ? Card : null;
            var connection = new StampConnection(terminal ? Terminal : Mobile, stamp.Channel, true,
                [new(workplace.Person, card, !Revoked)]);
            return Task.FromResult(new StampAdmissionProof(connection, SourceRevision, card, terminal ? 1L : null));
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
        var admissions = await Task.WhenAll(journal.Admit(tenant, company, @case, end, ct),
            competing.Admit(tenant, company, @case, end, ct));
        Assert.Single(admissions, created => created);
        Assert.Single(admissions, created => !created);
        Assert.False(await journal.Admit(tenant, company, @case, end, ct));
        authority.Revoked = true;
        await Refused(Failure.Forbidden, () => journal.Admit(tenant, company, @case, end, ct));
        authority.Revoked = false;
        authority.SourceRevision++;
        await Refused(Failure.Conflict, () => journal.Admit(tenant, company, @case, end, ct));
        authority.SourceRevision--;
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
        await journal.Admit(tenant, company, late, end, ct);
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
        await journal.Admit(tenant, company, last, end, ct);
        var stale = await periods.Read(tenant, company, jan.Month, ct);
        Assert.Equal("Stamp", stale.Blocked);
        Assert.True(Assert.Single(stale.Items).Submission.Stale);
        await Refused(Failure.Conflict, () => reviews.Decide(tenant, company, open.Receipt.Id, new(Guid.NewGuid(), true), ct));
        await journal.Withdraw(tenant, company, last, Guid.NewGuid(), ct);
        Assert.True(Assert.Single((await periods.Read(tenant, company, jan.Month, ct)).Items).Submission.Stale);

        // Runtime privileges are append-only and the unscoped connection sees
        // no rows. Inspect only from the isolated fixture's bootstrap role.
        await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("DELETE FROM time_tracking.stamp_event", ct));
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM time_tracking.stamp_event").SingleAsync(ct));
        await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        Assert.Equal(7, await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM time_tracking.stamp_event WHERE tenant_id={tenant}").SingleAsync(ct));
        Assert.Equal(3, await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM time_tracking.stamp_resolution WHERE tenant_id={tenant}").SingleAsync(ct));
        Assert.Equal(2, await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM time_tracking.timesheet WHERE tenant_id={tenant}").SingleAsync(ct));
    }

    private static async Task Refused(Failure failure, Func<Task> action) =>
        Assert.Equal(failure, (await Assert.ThrowsAsync<ModuleException>(action)).Failure);
}
