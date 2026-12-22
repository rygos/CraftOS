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
