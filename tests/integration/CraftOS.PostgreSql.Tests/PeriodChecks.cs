using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

// Real runtime role, SQL scopes and decisions. Only the clock, tenant gate and
// directory are fixtures here. The migrated host exercises the real bindings.
internal static class PeriodChecks
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    private enum Outcome { Approve, Reject, TransferAndWithdraw }

    private sealed record Access(ModuleActor Actor, Guid Employee, Dictionary<Guid, Guid> Branches)
        : ITenantGate, IOwnTimeEmployee, ICorrectionScope
    {
        public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
            tenantId == Actor.TenantId ? action(Actor) : throw ModuleException.Missing();

        public Task<Guid?> Resolve(Guid tenant, Guid company, CancellationToken ct) => Task.FromResult<Guid?>(Employee);

        public Task<Guid?> Branch(Guid tenant, Guid company, Guid employee, Guid user, Guid membership,
            CancellationToken ct) => Task.FromResult<Guid?>(Branches.TryGetValue(employee, out var id) ? id : null);
    }

    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        await using var db = new TimeTrackingDbContext(TimeTrackingDbContext.Configure(connectionString));
        await db.Database.OpenConnectionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        foreach (var extend in new[] { true, false })
        foreach (var outcome in Enum.GetValues<Outcome>())
            await AcrossBoundary(db, extend, outcome, ct);
        await MobileAfterApprovedMonth(db, "2025-03", "2025-03-30T01:59:59.9999999+01:00",
            "2025-03-30T03:00:00+02:00", 1, ct);
        await MobileAfterApprovedMonth(db, "2025-10", "2025-10-26T02:30:00+02:00",
            "2025-10-26T02:30:00.0000001+01:00", TimeSpan.TicksPerHour + 1, ct);
    }

    // The existing tenant/actor/employee and correction-scope directory, and
    // the mobile grant/signature guard, are synthetic fixtures. The actual
    // database, runtime RLS, receipt/shift writer, person lock and persisted
    // period submissions and independent decisions are exercised. Historical
    // inputs are not claims of a real grant or sign-in in 2025.
    private sealed class HistoricalServiceGuard(Access access, Guid company,
        Guid device, OwnAttendanceOperation operation) : IOwnAttendanceGuard
    {
        internal int Calls { get; private set; }
        internal int Rechecks { get; private set; }

        public Task<T> WithDelivery<T>(OwnAttendanceDeliveryCheck check,
            Func<OwnAttendanceAuthority, Task<T>> apply, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            ++Calls;
            Assert.Equal(access.Actor.TenantId, check.TenantId);
            Assert.Equal(company, check.CompanyId);
            Assert.Equal(access.Actor.UserId, check.UserId);
            Assert.Equal(access.Actor.MembershipId, check.MembershipId);
            Assert.Equal(device, check.DeviceId);
            Assert.Equal(1, check.CaptureRevision);
            Assert.Equal(1, check.CurrentRevision);
            Assert.Equal(operation.Start.UtcTicks, check.Start.UtcTicks);
            Assert.Equal(operation.End.UtcTicks, check.End.UtcTicks);
            Assert.Equal(operation.CapturedAt.UtcTicks, check.CapturedAt.UtcTicks);
            Assert.Equal(operation.Digest(), check.Digest);
            // Deliberately inert bytes: this guard does not validate any key or
            // signature, and is never registered in a real Host.
            Assert.Equal(new byte[91], check.PublicKey);
            Assert.Equal(new byte[8], check.Signature);
            return apply(new(access.Employee, access.Actor.UserId, access.Actor.MembershipId, token =>
            {
                token.ThrowIfCancellationRequested();
                ++Rechecks;
                return Task.CompletedTask;
            }));
        }
    }

    private static async Task MobileAfterApprovedMonth(TimeTrackingDbContext db, string month,
        string start, string end, long expectedTicks, CancellationToken ct)
    {
        var tenant = Guid.NewGuid();
        var company = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var branches = new Dictionary<Guid, Guid>();
        Access Member(params string[] rights) => new(new(tenant, Guid.NewGuid(), Guid.NewGuid(), false,
            new HashSet<string>(rights) { "timetracking.self.read" }, [new(company, "Prüfwerk")]), Guid.NewGuid(), branches);
        var employee = Member("timetracking.self.write", "timetracking.self.submit");
        var reviewer = Member("timetracking.periods.read", "timetracking.periods.decide");
        branches[employee.Employee] = branches[reviewer.Employee] = branch;
        var own = new OwnTimesheets(db, employee, employee);
        var other = new OwnTimesheets(db, reviewer, reviewer);
        // Both calendar months are historically complete. Use the actual clock;
        // never change the system clock or fabricate a historical issued grant.
        var periods = new TimePeriods(db, own, employee, TimeProvider.System);
        var reviews = new TimePeriods(db, other, reviewer, TimeProvider.System);
        var seedStart = month + "-01T08:00:00Z";
        var seedEnd = month + "-01T08:10:00Z";
        var seed = await own.Record(tenant, company, new(Guid.NewGuid(), seedStart, seedEnd,
            [new("Work", seedStart, seedEnd)]), ct);
        Assert.True(seed.Created);
        var originalTotals = new PeriodDurations("6000000000", "0", "0", "0");
        var initial = await periods.Read(tenant, company, month, ct);
        Assert.Equal(originalTotals, initial.Current.TotalsTicks);
        Assert.NotNull(initial.Preview);
        Assert.Empty(initial.Items);

        async Task<PeriodReceipt> Approve(OwnPeriod candidate, long version)
        {
            Assert.Null(candidate.Blocked);
            Assert.NotNull(candidate.Preview);
            var submit = await periods.Submit(tenant, company, month, new(Guid.NewGuid(), candidate.Preview), ct);
            Assert.True(submit.Created);
            Assert.Equal(version, submit.Receipt.Version);
            var queued = Assert.Single((await reviews.Queue(tenant, company, null, ct)).Items);
            Assert.Equal(submit.Receipt.Id, queued.Id);
            Assert.Equal(candidate.Current.TotalsTicks, queued.Report.TotalsTicks);
            await reviews.Decide(tenant, company, queued.Id, new(Guid.NewGuid(), true), ct);
            return submit.Receipt;
        }

        var first = await Approve(initial, 1);
        var approved = await periods.Read(tenant, company, month, ct);
        Assert.Equal("Unchanged", approved.Blocked);
        Assert.Null(approved.Preview);
        var historical = Assert.Single(approved.Items);
        Assert.Equal(first.Id, historical.Submission.Id);
        Assert.True(historical.Decision?.Approved);
        Assert.Equal(originalTotals, historical.Submission.Report.TotalsTicks);
        var immutable = System.Text.Json.JsonSerializer.Serialize(historical);

        var begin = DateTimeOffset.Parse(start, System.Globalization.CultureInfo.InvariantCulture);
        var finish = DateTimeOffset.Parse(end, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(expectedTicks, finish.UtcTicks - begin.UtcTicks);
        var capture = finish.AddTicks(1);
        var device = Guid.NewGuid();
        var operation = new OwnAttendanceOperation(new(tenant, company, employee.Actor.UserId,
            employee.Actor.MembershipId, device), Guid.NewGuid(), 1, 0, capture, begin, finish,
            [new(TimeKind.Work, begin, finish)]);
        var guard = new HistoricalServiceGuard(employee, company, device, operation);
        var mobile = new OwnAttendanceReceipts(db, employee, guard);
        var input = new DeliverOwnAttendance(employee.Actor.UserId, employee.Actor.MembershipId, device,
            1, 1, 0, capture.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            new(operation.OperationId, start, end, [new("Work", start, end)]), new byte[91], new byte[8]);
        var applied = await mobile.Deliver(tenant, company, input, ct);
        Assert.True(applied.Created);
        Assert.Equal("applied", applied.Receipt.State);
        Assert.Equal(operation.OperationId, applied.Receipt.OperationId);
        Assert.Equal(Convert.ToHexString(operation.Digest()), applied.Receipt.Digest);
        Assert.NotNull(applied.Receipt.TimesheetId);
        var saved = await own.Read(tenant, company, applied.Receipt.TimesheetId.Value, ct);
        Assert.Equal(begin.UtcTicks, saved.Start.Ticks);
        Assert.Equal(finish.UtcTicks, saved.End.Ticks);
        var interval = Assert.Single(saved.Intervals);
        Assert.Equal(new RecordedInterval("Work", begin.UtcDateTime, finish.UtcDateTime), interval);
        Assert.Equal(new DurationTicks(expectedTicks.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "0", "0"), saved.TotalsTicks);

        var replay = await mobile.Deliver(tenant, company, input, ct);
        Assert.False(replay.Created);
        Assert.Equal(applied.Receipt, replay.Receipt);
        Assert.Equal(2, guard.Calls);
        Assert.Equal(4, guard.Rechecks);
        Assert.Equal(2, (await own.List(tenant, company, null, ct)).Items.Length);

        // A newly received historical time does not auto-approve, alter or
        // invalidate the immutable already-approved snapshot. It requires a
        // new explicit submission and independent approval of the successor.
        var changed = await periods.Read(tenant, company, month, ct);
        var updatedTotals = new PeriodDurations((6_000_000_000L + expectedTicks).ToString(
            System.Globalization.CultureInfo.InvariantCulture), "0", "0", "0");
        Assert.Equal(updatedTotals, changed.Current.TotalsTicks);
        Assert.Equal(2, changed.Current.Intervals.Length);
        Assert.Equal(interval, changed.Current.Intervals[1]);
        Assert.Null(changed.Blocked);
        Assert.NotNull(changed.Preview);
        Assert.Equal(immutable, System.Text.Json.JsonSerializer.Serialize(Assert.Single(changed.Items)));
        Assert.Empty((await reviews.Queue(tenant, company, null, ct)).Items);
        var second = await Approve(changed, 2);
        Assert.NotEqual(first.Id, second.Id);
        var final = await periods.Read(tenant, company, month, ct);
        Assert.Equal("Unchanged", final.Blocked);
        Assert.Null(final.Preview);
        Assert.Equal(2, final.Items.Length);
        var successor = final.Items[0];
        Assert.Equal(second.Id, successor.Submission.Id);
        Assert.Equal(first.Id, successor.Submission.PreviousId);
        Assert.Equal(2, successor.Submission.Version);
        Assert.True(successor.Decision?.Approved);
        Assert.Equal(updatedTotals, successor.Submission.Report.TotalsTicks);
        Assert.Equal(interval, successor.Submission.Report.Intervals[1]);
        Assert.Equal(immutable, System.Text.Json.JsonSerializer.Serialize(final.Items[1]));
        Assert.Empty((await reviews.Queue(tenant, company, null, ct)).Items);
    }

    private static async Task AcrossBoundary(TimeTrackingDbContext db, bool extend, Outcome outcome, CancellationToken ct)
    {
        var tenant = Guid.NewGuid();
        var company = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var branches = new Dictionary<Guid, Guid>();
        Access Member(params string[] rights) => new(new(tenant, Guid.NewGuid(), Guid.NewGuid(), false,
            new HashSet<string>(rights) { "timetracking.self.read" }, [new(company, "Prüfwerk")]), Guid.NewGuid(), branches);
        var employee = Member("timetracking.self.write", "timetracking.self.correct", "timetracking.self.submit");
        var reviewer = Member("timetracking.corrections.read", "timetracking.corrections.decide",
            "timetracking.periods.read", "timetracking.periods.decide");
        branches[employee.Employee] = branches[reviewer.Employee] = branch;
        var own = new OwnTimesheets(db, employee, employee);
        var other = new OwnTimesheets(db, reviewer, reviewer);
        var cutoff = new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.FromHours(1));
        var clock = new Clock(cutoff.AddTicks(-1));
        var periods = new TimePeriods(db, own, employee, clock);
        var reviews = new TimePeriods(db, other, reviewer, clock);
        const string start = "2027-01-31T23:30:00+01:00";
        const string earlier = "2027-01-31T23:55:00+01:00";
        const string later = "2027-02-01T00:15:00+01:00";
        string end = extend ? earlier : later;
        var original = await own.Record(tenant, company, new(Guid.NewGuid(), start, end,
            [new("Work", start, end)]), ct);
        // February is otherwise submittable, even for a proposed extension into it.
        const string departure = "2027-02-01T08:00:00+01:00";
        const string arrival = "2027-02-01T08:01:00+01:00";
        await own.Record(tenant, company, new(Guid.NewGuid(), departure, arrival,
            [new("Travel", departure, arrival)]), ct);
        Assert.Equal(Failure.Conflict, (await Assert.ThrowsAsync<ModuleException>(() =>
            periods.Read(tenant, company, "2027-02", ct))).Failure);
        clock.Now = cutoff;
        var january = await periods.Read(tenant, company, "2027-01", ct);
        var february = await periods.Read(tenant, company, "2027-02", ct);
        var corrections = new TimeCorrections(db, own, employee);
        var decisions = new TimeCorrections(db, other, reviewer);
        Task<CorrectionResult> Request() => corrections.Request(tenant, company, original.Sheet.Id,
            new(Guid.NewGuid(), 0, extend ? later : earlier, "Arbeitsende abgeglichen"), ct);
        var request = await Request();
        if (outcome == Outcome.TransferAndWithdraw)
        {
            // A permanent move. Neither the old nor the new branch can decide the old request.
            var destination = Guid.NewGuid();
            branches[employee.Employee] = destination;
            foreach (var location in new[] { branch, destination })
            {
                branches[reviewer.Employee] = location;
                Assert.Empty((await decisions.Queue(tenant, company, null, ct)).Items);
                Assert.Equal(Failure.NotFound, (await Assert.ThrowsAsync<ModuleException>(() =>
                    decisions.Decide(tenant, company, request.Receipt.Id, new(Guid.NewGuid(), true), ct))).Failure);
            }
        }
        foreach (var before in new[] { january, february })
        {
            Assert.NotNull(before.Preview);
            var blocked = await periods.Read(tenant, company, before.Month, ct);
            Assert.Equal("Correction", blocked.Blocked);
            Assert.Null(blocked.Preview);
            Assert.Equal(Failure.Conflict, (await Assert.ThrowsAsync<ModuleException>(() =>
                periods.Submit(tenant, company, before.Month, new(Guid.NewGuid(), before.Preview), ct))).Failure);
        }
        var approve = outcome == Outcome.Approve;
        if (outcome == Outcome.TransferAndWithdraw)
        {
            var input = new WithdrawCorrection(Guid.NewGuid());
            Task<CorrectionResult> Withdraw() => corrections.Withdraw(tenant, company, original.Sheet.Id,
                request.Receipt.Id, input, ct);
            Assert.True((await Withdraw()).Created);
            Assert.False((await Withdraw()).Created);
            var history = await corrections.History(tenant, company, original.Sheet.Id, ct);
            Assert.Equal(0, history.Version);
            var entry = Assert.Single(history.Items);
            Assert.NotNull(entry.WithdrawnAt);
            Assert.Null(entry.Decision);
        }
        else
            await decisions.Decide(tenant, company, request.Receipt.Id, new(Guid.NewGuid(), approve), ct);

        var months = new[] { january.Month, february.Month };
        static PeriodDurations Expected(string month, bool crosses) => month == "2027-01"
            ? new(crosses ? "18000000000" : "15000000000", "0", "0", "0")
            : new(crosses ? "9000000000" : "0", "600000000", "0", "0");

        async Task<Guid> Submit(string month)
        {
            var current = await periods.Read(tenant, company, month, ct);
            Assert.Null(current.Blocked);
            Assert.NotNull(current.Preview);
            Assert.Equal(Expected(month, extend == approve), current.Current.TotalsTicks);
            var result = await periods.Submit(tenant, company, month, new(Guid.NewGuid(), current.Preview), ct);
            Assert.True(result.Created);
            return result.Receipt.Id;
        }

        if (outcome == Outcome.TransferAndWithdraw)
        {
            // A new proposal invalidates both pending submissions permanently,
            // even if the applicant withdraws that proposal immediately.
            var first = new Dictionary<string, Guid>();
            foreach (var month in months) first.Add(month, await Submit(month));
            var next = await Request();
            await corrections.Withdraw(tenant, company, original.Sheet.Id, next.Receipt.Id, new(Guid.NewGuid()), ct);
            foreach (var (month, id) in first)
            {
                var pending = await periods.Read(tenant, company, month, ct);
                Assert.Equal("Pending", pending.Blocked);
                Assert.True(Assert.Single(pending.Items).Submission.Stale);
                Assert.Equal(Failure.Conflict, (await Assert.ThrowsAsync<ModuleException>(() =>
                    reviews.Decide(tenant, company, id, new(Guid.NewGuid(), true), ct))).Failure);
                if (month == january.Month)
                    await reviews.Decide(tenant, company, id, new(Guid.NewGuid(), false), ct);
                else
                    await periods.Withdraw(tenant, company, id, new(Guid.NewGuid()), ct);
            }
        }

        var approvedMonths = new Dictionary<string, PeriodEntry[]>();
        foreach (var month in months)
        {
            var id = await Submit(month);
            var item = Assert.Single((await reviews.Queue(tenant, company, null, ct)).Items);
            Assert.Equal(id, item.Id);
            Assert.Equal(Expected(month, extend == approve), item.Report.TotalsTicks);
            await reviews.Decide(tenant, company, item.Id, new(Guid.NewGuid(), true), ct);
            var approved = await periods.Read(tenant, company, month, ct);
            Assert.Equal("Unchanged", approved.Blocked);
            Assert.Equal(outcome == Outcome.TransferAndWithdraw ? 2 : 1, approved.Items.Length);
            Assert.Equal(id, approved.Items[0].Submission.Id);
            Assert.True(approved.Items[0].Decision?.Approved);
            approvedMonths.Add(month, approved.Items);
        }
        if (outcome != Outcome.TransferAndWithdraw) return;

        // Only a newly approved correction changes the current split. All
        // previous submissions and their decisions must remain identical.
        var fresh = await Request();
        await decisions.Decide(tenant, company, fresh.Receipt.Id, new(Guid.NewGuid(), true), ct);
        foreach (var (month, history) in approvedMonths)
        {
            var updated = await periods.Read(tenant, company, month, ct);
            Assert.NotNull(updated.Preview);
            Assert.Equal(Expected(month, extend), updated.Current.TotalsTicks);
            Assert.Equal(System.Text.Json.JsonSerializer.Serialize(history),
                System.Text.Json.JsonSerializer.Serialize(updated.Items));
        }
    }
}
