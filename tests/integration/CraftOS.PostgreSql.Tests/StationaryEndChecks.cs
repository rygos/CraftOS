using System.Text.Json;
using CraftOS.Context;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static partial class PendingStampChecks
{
    private sealed class EndClock(DateTimeOffset now) : TimeProvider
    {
        internal int Reads;
        internal DateTimeOffset Now = now;
        public override DateTimeOffset GetUtcNow()
        {
            Interlocked.Increment(ref Reads);
            return Now;
        }
    }

    private static async Task VerifyStationaryEnd(TimeTrackingDbContext db, string connectionString,
        bool startReceived, CancellationToken ct)
    {
        // Separate physical connections force the actual PostgreSQL lock path.
        var options = TimeTrackingDbContext.Configure(connectionString);
        await using var other = new TimeTrackingDbContext(options);
        await other.Database.OpenConnectionAsync(ct);
        await other.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        try
        {
            await StationaryEndScenario(db, other, startReceived, ct);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        }
    }

    private static async Task StationaryEndScenario(TimeTrackingDbContext db, TimeTrackingDbContext other,
        bool startReceived, CancellationToken ct)
    {
        var tenant = Guid.NewGuid();
        var company = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var branches = new Dictionary<Guid, Guid>();
        Access Member(params string[] rights)
        {
            var id = Guid.NewGuid();
            branches.Add(id, branch);
            return new(new(tenant, Guid.NewGuid(), Guid.NewGuid(), false,
                new HashSet<string>(rights) { "timetracking.self.read" }, [new(company, "Prüfwerk")]), id, branches);
        }
        var me = Member("timetracking.self.write", "timetracking.self.submit");
        var reviewer = Member("timetracking.periods.read", "timetracking.periods.decide");
        var own = new OwnTimesheets(db, me, me);
        var registry = new Authority();
        var start = new DateTimeOffset(2027, 1, 4, 7, 0, 0, TimeSpan.Zero).AddTicks(7);
        var end = start.AddMinutes(135);
        var clock = new EndClock(end);
        var journal = new PendingStampJournal(db, own, me, registry);
        var place = new StampWorkplace(new(tenant, company, me.Employee), branch);
        var binding = new StationaryEndProof(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            place, me.Actor.UserId, me.Actor.MembershipId, registry.Terminal, 1, registry.Card, 1);
        using var reader = new SimulatedStampReader(binding);
        var terminal = journal.StationaryEnds(reader, clock);
        var competing = new PendingStampJournal(other, new OwnTimesheets(other, me, me), me, registry);
        var concurrent = competing.StationaryEnds(reader, clock);
        var caseId = binding.CaseId;
        var eventId = binding.EventId;
        Task<StationaryEndReceipt> Receive(StationaryEndAttempt tap) =>
            terminal.Receive(tenant, company, eventId, tap, ct);
        var later = new Clock(new(2027, 2, 2, 0, 0, 0, TimeSpan.Zero));
        var periods = new TimePeriods(db, own, me, later);
        var reviews = new TimePeriods(db, new OwnTimesheets(db, reviewer, reviewer), reviewer, later);
        const string from = "2026-12-04T08:00:00+01:00", until = "2026-12-04T09:00:00.0000001+01:00";
        var original = await own.Record(tenant, company, new(Guid.NewGuid(), from, until,
            [new("Work", from, until)]), ct);
        var month = await periods.Read(tenant, company, "2026-12", ct);
        var submitted = await periods.Submit(tenant, company, month.Month, new(Guid.NewGuid(), month.Preview), ct);
        await reviews.Decide(tenant, company, submitted.Receipt.Id, new(Guid.NewGuid(), true), ct);
        var approved = Assert.Single((await periods.Read(tenant, company, month.Month, ct)).Items);
        Assert.True(approved.Decision?.Approved);

        // Synthetic original phone queue. Berlin 08:00, 09:30, 09:45.
        var queue = new[]
        {
            registry.At(StampAction.Start, start), registry.At(StampAction.Pause, start.AddMinutes(90)),
            registry.At(StampAction.Resume, start.AddMinutes(105))
        };
        var manifest = queue.Select(e => e.Id).Append(eventId).ToArray();
        if (startReceived) Assert.True(await journal.Admit(tenant, company, caseId, queue[0], ct));
        async Task NoNewSheet()
        {
            Assert.Equal(original.Sheet.Id, Assert.Single((await own.List(tenant, company, null, ct)).Items).Id);
            var current = await periods.Read(tenant, company, month.Month, ct);
            Assert.Equal(JsonSerializer.Serialize(approved), JsonSerializer.Serialize(Assert.Single(current.Items)));
        }

        await Refused(Failure.Invalid, () => terminal.Receive(tenant, company, Guid.Empty, reader.Tap(), ct));
        await Refused(Failure.Forbidden, () => Receive(default));
        await Refused(Failure.Forbidden, () => Receive(new(Guid.NewGuid())));
        using (var foreignReader = new SimulatedStampReader(binding))
            await Refused(Failure.Forbidden, () => Receive(foreignReader.Tap()));
        var expired = reader.Tap();
        reader.ChallengeExpired = true;
        await Refused(Failure.Forbidden, () => Receive(expired));
        reader.ChallengeExpired = false;
        await Refused(Failure.Forbidden, () => Receive(expired));
        await Refused(Failure.Forbidden, () => Receive(reader.Tap(registeredTerminal: false)));
        await Refused(Failure.Forbidden, () => Receive(reader.Tap(registeredCard: false)));
        await Refused(Failure.Forbidden, () =>
            terminal.Receive(tenant, company, Guid.NewGuid(), reader.Tap(), ct));
        var attempted = reader.Verifications;
        await Refused(Failure.NotFound, () =>
            terminal.Receive(tenant, Guid.NewGuid(), eventId, reader.Tap(), ct));
        Assert.Equal(attempted, reader.Verifications);
        Assert.Equal(0, clock.Reads);
        var mobile = new OnlineStampAuthority(place, me.Actor.UserId, me.Actor.MembershipId, Guid.NewGuid(),
            registry.Mobile, registry.SourceRevision);
        var bound = await VerifyCaseLink(journal, clock, reader, caseId, mobile, ct);
        if (startReceived)
        {
            clock.Now = start;
            await Refused(Failure.Conflict, () => Receive(reader.Tap()));
            clock.Now = end;
        }

        // Loss of the registration between the actual insert and commit
        // rolls the event, case and any period invalidation back together.
        await Refused(Failure.Forbidden, () => Receive(reader.Tap(beforeRecheck: () =>
        {
            reader.TerminalStopped = true;
            return Task.CompletedTask;
        })));
        Assert.True(reader.TerminalStopped);
        reader.TerminalStopped = false;
        await Refused(Failure.Forbidden, () => Receive(reader.Tap(beforeRecheck: () =>
        {
            registry.Revoked = true;
            return Task.CompletedTask;
        })));
        Assert.True(registry.Revoked);
        registry.Revoked = false;
        registry.DenyAt = registry.Checks + 2;
        await Refused(Failure.Forbidden, () => Receive(reader.Tap()));
        registry.DenyAt = int.MaxValue;
        Assert.Equal(startReceived ? "Stamp" : "Empty", (await periods.Read(tenant, company, "2027-01", ct)).Blocked);
        await NoNewSheet();
        var priorReads = clock.Reads;
        var once = reader.Tap();
        var duplicate = reader.Tap();
        var accepted = await Task.WhenAll(
            journal.StationaryEnds(bound, clock).Receive(tenant, company, eventId, once, ct),
            competing.StationaryEnds(bound, clock).Receive(tenant, company, eventId, duplicate, ct));
        Assert.Single(accepted, r => r.Created);
        var replay = Assert.Single(accepted, r => !r.Created);
        Assert.Equal(new StationaryEndReceipt(eventId, end, false), replay);
        Assert.Equal(priorReads + 1, clock.Reads);
        await Refused(Failure.Forbidden, () => Receive(once));
        await Refused(Failure.Forbidden, () => Receive(duplicate));
        bound.Current = null;
        await Refused(Failure.Forbidden, () =>
            journal.StationaryEnds(bound, clock).Receive(tenant, company, eventId, reader.Tap(), ct));
        bound.Current = mobile;
        Assert.Equal(replay, await journal.StationaryEnds(bound, clock).Receive(tenant, company, eventId, reader.Tap(), ct));

        // The end alone and a known start plus end both remain unresolved.
        // A terminal cannot declare the phone's manifest or add a second end.
        await NoNewSheet();
        var pending = await periods.Read(tenant, company, "2027-01", ct);
        Assert.Equal("Stamp", pending.Blocked);
        Assert.Null(pending.Preview);
        Assert.Empty(pending.Current.Intervals);
        var request = Guid.NewGuid();
        Task<StampJournalReceipt> Confirm() => journal.Reconcile(tenant, company, caseId, request, ct);
        await Refused(Failure.Conflict, Confirm);
        reader.Current = binding with { EventId = Guid.NewGuid() };
        await Refused(Failure.Conflict, () =>
            terminal.Receive(tenant, company, reader.Current.EventId, reader.Tap(), ct));
        reader.Current = binding with { CaseId = Guid.NewGuid(), EventId = Guid.NewGuid() };
        await Refused(Failure.Conflict, () =>
            terminal.Receive(tenant, company, reader.Current.EventId, reader.Tap(), ct));
        reader.Current = binding with { CaseId = Guid.NewGuid() };
        await Refused(Failure.Conflict, () => Receive(reader.Tap()));
        reader.Current = binding;

        // 10:20 in Berlin. Delivery of a known start reuses its ID.
        clock.Now = start.AddMinutes(140);
        registry.Manifest = manifest;
        for (var index = 0; index < queue.Length; index++)
        {
            Assert.Equal(!startReceived || index > 0, await journal.Admit(tenant, company, caseId, queue[index], ct));
            Assert.False(await journal.Admit(tenant, company, caseId, queue[index], ct));
            if (index < 2) await Refused(Failure.Conflict, Confirm);
            await NoNewSheet();
        }
        Assert.Equal(replay, await Receive(reader.Tap()));
        var receipt = await Confirm();
        Assert.Equal(receipt, await Confirm());
        var sheet = await own.Read(tenant, company, receipt.ShiftId!.Value, ct);
        Assert.Equal(new DurationTicks("72000000000", "0", "9000000000"), sheet.TotalsTicks);
        Assert.Equal(new[] { "Work", "Break", "Work" }, sheet.Intervals.Select(i => i.Kind));
        Assert.Equal(queue.Select(e => e.At.UtcDateTime), sheet.Intervals.Select(i => i.Start));
        Assert.Equal(end.UtcDateTime, sheet.End);
        Assert.Equal(2, (await own.List(tenant, company, null, ct)).Items.Length);
        Assert.Equal(JsonSerializer.Serialize(approved),
            JsonSerializer.Serialize(Assert.Single((await periods.Read(tenant, company, month.Month, ct)).Items)));

        // Even with no other pending case, an event ID cannot move to another case.
        reader.Current = binding with { CaseId = Guid.NewGuid() };
        await Refused(Failure.Conflict, () => Receive(reader.Tap()));
        reader.Current = binding;
        await VerifyEndReplay(db, other, me, registry, reader, terminal, concurrent, binding, replay, ct);
        Assert.Equal(priorReads + 1, clock.Reads);
        Assert.Equal(receipt, await Confirm());
    }

    private static async Task VerifyEndReplay(TimeTrackingDbContext db, TimeTrackingDbContext other,
        Access me, Authority registry, SimulatedStampReader reader, IStationaryEndReceiver terminal,
        IStationaryEndReceiver concurrent, StationaryEndProof proof, StationaryEndReceipt replay, CancellationToken ct)
    {
        var (tenant, company, employee) = proof.Workplace.Person;
        Task<StationaryEndReceipt> Repeat() => terminal.Receive(tenant, company, proof.EventId, reader.Tap(), ct);
        reader.SessionExpired = true;
        await Refused(Failure.Forbidden, Repeat);
        reader.SessionExpired = false;
        reader.TerminalStopped = true;
        await Refused(Failure.Forbidden, Repeat);
        reader.TerminalStopped = false;
        me.Branches[employee] = Guid.NewGuid();
        await Refused(Failure.Forbidden, Repeat);
        me.Branches[employee] = proof.Workplace.BranchId;
        reader.Current = proof with { CardRevision = 2 };
        await Refused(Failure.Forbidden, Repeat);
        registry.CardRevision++;
        await Refused(Failure.Conflict, Repeat);
        registry.CardRevision--;
        reader.Current = proof with { TerminalRevision = 2 };
        await Refused(Failure.Forbidden, Repeat);
        registry.SourceRevision++;
        await Refused(Failure.Conflict, Repeat);
        registry.SourceRevision--;
        reader.Current = proof with { CardAssignmentId = Guid.NewGuid() };
        await Refused(Failure.Forbidden, Repeat);
        reader.Current = proof with { TerminalId = Guid.NewGuid() };
        await Refused(Failure.Forbidden, Repeat);
        reader.Current = proof;
        registry.Revoked = true;
        await Refused(Failure.Forbidden, Repeat);
        // No indication whether this person's event ID is already occupied.
        var foreignCase = Guid.NewGuid();
        foreach (var id in new[] { proof.EventId, Guid.NewGuid() })
        {
            reader.Current = proof with { CaseId = foreignCase, EventId = id };
            await Refused(Failure.Forbidden, () => terminal.Receive(tenant, company, id, reader.Tap(), ct));
        }
        reader.Current = proof;
        registry.Revoked = false;
        registry.SourceRevision++;
        await Refused(Failure.Forbidden, Repeat);
        registry.SourceRevision--;

        // Observe a genuine lock wait before revoking a previously valid tap.
        // The verifier must not run until the person lock has been acquired.
        var pid = await other.Database.SqlQueryRaw<int>("SELECT pg_backend_pid() AS \"Value\"").SingleAsync(ct);
        var checks = reader.Verifications;
        await using var blocker = await db.Database.BeginTransactionAsync(ct);
        await db.LockPerson(tenant, company, employee, ct);
        var waiting = concurrent.Receive(tenant, company, proof.EventId, reader.Tap(), ct);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            while (!await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS (SELECT 1 FROM pg_catalog.pg_locks
                    WHERE pid={pid} AND locktype='advisory' AND NOT granted) AS "Value"
                """).SingleAsync(timeout.Token))
                await Task.Delay(10, timeout.Token);
            Assert.Equal(checks, reader.Verifications);
            reader.CardStopped = true;
        }
        finally
        {
            await blocker.RollbackAsync(ct);
        }
        await Refused(Failure.Forbidden, () => waiting);
        Assert.Equal(checks + 1, reader.Verifications);
        reader.CardStopped = false;
        Assert.Equal(replay, await Repeat());
    }
}
