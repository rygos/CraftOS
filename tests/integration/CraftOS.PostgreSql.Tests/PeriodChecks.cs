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

    private sealed record Access(ModuleActor Actor, Guid Employee, Guid BranchId)
        : ITenantGate, IOwnTimeEmployee, ICorrectionScope
    {
        public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
            tenantId == Actor.TenantId ? action(Actor) : throw ModuleException.Missing();

        public Task<Guid?> Resolve(Guid tenant, Guid company, CancellationToken ct) => Task.FromResult<Guid?>(Employee);

        public Task<Guid?> Branch(Guid tenant, Guid company, Guid employee, Guid user, Guid membership,
            CancellationToken ct) => Task.FromResult<Guid?>(BranchId);
    }

    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        await using var db = new TimeTrackingDbContext(TimeTrackingDbContext.Configure(connectionString));
        await db.Database.OpenConnectionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        foreach (var extend in new[] { true, false })
        foreach (var approve in new[] { true, false })
            await AcrossBoundary(db, extend, approve, ct);
    }

    private static async Task AcrossBoundary(TimeTrackingDbContext db, bool extend, bool approve, CancellationToken ct)
    {
        var tenant = Guid.NewGuid();
        var company = Guid.NewGuid();
        var branch = Guid.NewGuid();
        Access Member(params string[] rights) => new(new(tenant, Guid.NewGuid(), Guid.NewGuid(), false,
            new HashSet<string>(rights) { "timetracking.self.read" }, [new(company, "Prüfwerk")]), Guid.NewGuid(), branch);
        var employee = Member("timetracking.self.write", "timetracking.self.correct", "timetracking.self.submit");
        var reviewer = Member("timetracking.corrections.read", "timetracking.corrections.decide",
            "timetracking.periods.read", "timetracking.periods.decide");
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
        var request = await new TimeCorrections(db, own, employee).Request(tenant, company, original.Sheet.Id,
            new(Guid.NewGuid(), 0, extend ? later : earlier, "Arbeitsende abgeglichen"), ct);
        foreach (var before in new[] { january, february })
        {
            Assert.NotNull(before.Preview);
            var blocked = await periods.Read(tenant, company, before.Month, ct);
            Assert.Equal("Correction", blocked.Blocked);
            Assert.Null(blocked.Preview);
            Assert.Equal(Failure.Conflict, (await Assert.ThrowsAsync<ModuleException>(() =>
                periods.Submit(tenant, company, before.Month, new(Guid.NewGuid(), before.Preview), ct))).Failure);
        }
        await new TimeCorrections(db, other, reviewer).Decide(tenant, company, request.Receipt.Id,
            new(Guid.NewGuid(), approve), ct);
        var crosses = extend == approve;
        foreach (var month in new[] { "2027-01", "2027-02" })
        {
            var current = await periods.Read(tenant, company, month, ct);
            Assert.Null(current.Blocked);
            var expected = month == "2027-01"
                ? new PeriodDurations(crosses ? "18000000000" : "15000000000", "0", "0", "0")
                : new PeriodDurations(crosses ? "9000000000" : "0", "600000000", "0", "0");
            Assert.Equal(expected, current.Current.TotalsTicks);
            var result = await periods.Submit(tenant, company, month, new(Guid.NewGuid(), current.Preview), ct);
            Assert.True(result.Created);
            var item = Assert.Single((await reviews.Queue(tenant, company, null, ct)).Items);
            Assert.Equal(result.Receipt.Id, item.Id);
            Assert.Equal(expected, item.Report.TotalsTicks);
            await reviews.Decide(tenant, company, item.Id, new(Guid.NewGuid(), true), ct);
            var approved = await periods.Read(tenant, company, month, ct);
            Assert.Equal("Unchanged", approved.Blocked);
            Assert.True(Assert.Single(approved.Items).Decision?.Approved);
        }
    }
}
