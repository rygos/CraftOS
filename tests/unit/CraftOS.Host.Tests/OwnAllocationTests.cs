using System.Text.Json;
using CraftOS.Context;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class OwnAllocationTests
{
    private static readonly TimesheetKey Key = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private static readonly DateTimeOffset Epoch = DateTimeOffset.UnixEpoch;

    private static AllocateTime Request() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 3, Guid.NewGuid(),
        "2026-10-25T02:30:00+02:00", "2026-10-25T02:30:00.0000001+01:00", true);

    [Fact]
    public void InputRequiresExactInstantsAndExplicitBillability()
    {
        var request = Request();
        var (start, end) = AllocationRules.Validate(request);
        Assert.Equal(TimeSpan.TicksPerHour + 1, end - start);
        Assert.Equal((start, end), AllocationRules.Validate(request with { Start = "2026-10-25T00:30:00Z" }));
        foreach (var invalid in new[]
        {
            request with { RequestId = Guid.Empty }, request with { CustomerId = Guid.Empty },
            request with { ProjectId = Guid.Empty }, request with { TaskId = Guid.Empty },
            request with { ProjectRevision = 0 }, request with { Start = null },
            request with { End = request.Start }, request with { End = "2026-10-25T00:29:59Z" },
            request with { Start = "2026-10-25T02:30:00" }, request with { End = "2026-10-25T01:30:00.00000001Z" }
        })
            Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() => AllocationRules.Validate(invalid)).Failure);
        var options = JsonSerializerOptions.Web;
        var json = JsonSerializer.Serialize(request with { Billable = false }, options);
        Assert.False(JsonSerializer.Deserialize<AllocateTime>(json, options)!.Billable);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AllocateTime>(
            json.Replace(",\"billable\":false", ""), options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AllocateTime>(
            json.Replace("{", "{\"orderId\":null,"), options));
    }

    [Fact]
    public void CoverageUsesHalfOpenWorkIncludingUnorderedAdjacentEntries()
    {
        static TimeInterval Row(TimeKind kind, int start, int end) => new(kind, Epoch.AddTicks(start), Epoch.AddTicks(end));
        var shift = new RecordedShift(Key, Epoch, Epoch.AddTicks(20), [
            Row(TimeKind.Work, 8, 12), Row(TimeKind.Break, 7, 8), Row(TimeKind.Work, 0, 4),
            Row(TimeKind.Work, 4, 7), Row(TimeKind.Travel, 12, 13), Row(TimeKind.Work, 13, 16),
            Row(TimeKind.Work, 17, 20)]);
        bool Covers(int start, int end) => AllocationRules.Covered(shift, Epoch.UtcTicks + start, Epoch.UtcTicks + end);
        Assert.True(Covers(0, 7));
        Assert.True(Covers(3, 5));
        Assert.True(Covers(8, 12));
        Assert.True(Covers(19, 20));
        Assert.False(Covers(0, 0));
        Assert.False(Covers(-1, 1));
        Assert.False(Covers(6, 9));
        Assert.False(Covers(11, 14));
        Assert.False(Covers(15, 18));
        Assert.False(Covers(19, 21));
    }

    [Fact]
    public void WorkAndVisibleAssignmentsAreSeparateEvenWithIdenticalLabels()
    {
        var shift = new RecordedShift(Key, Epoch, Epoch.AddHours(2), [new(TimeKind.Work, Epoch, Epoch.AddHours(2))]);
        var project = Guid.NewGuid();
        var task = new ActivityChoice(Guid.NewGuid(), "Prüfung", Guid.NewGuid(), "Paket",
            Guid.NewGuid(), "A-1", Guid.NewGuid(), "Werk");
        AllocatedTime Row(int start, int end, ActivityChoice activity, bool billable) =>
            new(Guid.NewGuid(), Key.Id, Guid.NewGuid(), project, "P-1", "Umbau", 4, activity,
                Epoch.AddMinutes(start).UtcDateTime, Epoch.AddMinutes(end).UtcDateTime, billable,
                AllocationRules.Ticks(TimeSpan.FromMinutes(end - start).Ticks));
        var page = AllocationRules.Page(false, shift,
            [Row(45, 75, task with { TaskId = Guid.NewGuid() }, false), Row(0, 45, task, true)]);
        Assert.Equal("72000000000", page.WorkTicks);
        Assert.Equal(new AllocationTotals("45000000000", "27000000000", "18000000000"), page.TotalsTicks);
        Assert.Equal(page.TotalsTicks, Assert.Single(page.Projects).TotalsTicks);
        Assert.Equal(page.TotalsTicks, Assert.Single(page.Orders).TotalsTicks);
        Assert.Equal([task.TaskId, page.Items[1].Activity.TaskId], page.Tasks.Select(t => t.Id));
        Assert.Equal("27000000000", page.Tasks[0].TotalsTicks.Assigned);
        Assert.Equal("0", page.Tasks[1].TotalsTicks.Billable);
        Assert.Equal("0", AllocationRules.Page(false, shift, []).TotalsTicks.Assigned);
    }

    [Fact]
    public void EveryRightHasAnIndependentPurpose()
    {
        string[] read = ["timetracking.self.read", "timetracking.self.allocate", "crm.customers.read",
            "crm.properties.read", "projects.directory.read", "projects.orders.read"];
        string[] all = [..read, "timetracking.self.write", "timetracking.billability.set"];
        static ModuleActor Actor(IEnumerable<string> rights, bool owner = false) =>
            new(Key.TenantId, Guid.NewGuid(), Guid.NewGuid(), owner, rights.ToHashSet(), [new(Key.CompanyId, "Werk")]);
        Assert.True(AllocationRules.Allowed(Actor(all), true));
        Assert.True(AllocationRules.Allowed(Actor([], true), true));
        foreach (var missing in all)
        {
            var actor = Actor(all.Except([missing]));
            Assert.False(AllocationRules.Allowed(actor, true));
            Assert.Equal(!read.Contains(missing), AllocationRules.Allowed(actor, false));
        }
    }
}
