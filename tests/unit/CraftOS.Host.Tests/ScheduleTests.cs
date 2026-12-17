using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects;
using CraftOS.Projects.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class ScheduleTests
{
    private static WorkTask Step(int length, params Guid[] after) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "task", "A", new(Guid.NewGuid(), "B"),
            new(2028, 2, 28), length, after, [], false);

    [Fact]
    public void BranchesConvergeOnlyAfterTheLastPredecessor()
    {
        var first = Step(2);
        var shortBranch = Step(2, first.Id);
        var longBranch = Step(6, first.Id);
        var handover = Step(1, longBranch.Id, shortBranch.Id);
        var tasks = new[] { handover, longBranch, shortBranch, first };
        var plan = WorkCalendar.Arrange(tasks, [], []);
        Assert.Equal(new DateOnly(2028, 2, 29), plan.Single(r => r.Task == first).End);
        Assert.Equal(new DateOnly(2028, 3, 7), plan.Single(r => r.Task == handover).Start);
        var delay = new WorkDelay(shortBranch.Id, new(2028, 3, 1), 3, "Strom", default, default,
            Guid.NewGuid(), DateTime.UnixEpoch);
        var delayed = WorkCalendar.Arrange(tasks, [delay], []);
        Assert.Equal(plan[^1].End, delayed[^1].End);
        Assert.Equal(new DateOnly(2028, 3, 9), WorkCalendar.Arrange(tasks, [delay, delay], [])[^1].End);
    }

    [Fact]
    public void AManualEarliestDateAndAReviewedCommitmentStayIndependent()
    {
        var a = Step(2);
        var b = Step(1, a.Id) with { Earliest = new(2028, 5, 1) };
        var contract = new WorkDeadline(Guid.NewGuid(), b.Id, new(2028, 4, 20), "A", "B", Guid.NewGuid(),
            DateTime.UnixEpoch, "approved", null, null, null);
        var later = contract with { Id = Guid.NewGuid(), Date = new(2028, 6, 1) };
        foreach (var status in new[] { "pending", "rejected" })
        {
            var row = WorkCalendar.Arrange([a, b], [], [contract, later with { Status = status }])[^1];
            Assert.Equal(11, row.VarianceDays);
            Assert.Equal(contract.Date, row.ContractDate);
            Assert.Equal(b.Earliest, row.Start);
        }
        Assert.Equal(-31, WorkCalendar.Arrange([a, b], [], [contract, later])[^1].VarianceDays);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void BadDurationCannotOverflowTheCalendar(int days) =>
        Assert.Throws<CustomerException>(() => WorkCalendar.Arrange([Step(days)], [], []));

    [Fact]
    public void CyclesAndUnknownReferencesAreRejectedInAnyComponent()
    {
        var task = Step(1);
        var next = Step(1, task.Id);
        Assert.Throws<CustomerException>(() => WorkCalendar.Arrange([next], [], []));
        Assert.Throws<CustomerException>(() => WorkCalendar.Arrange([task, next with { Predecessors = [task.Id, task.Id] }], [], []));
        Assert.Throws<CustomerException>(() => WorkCalendar.Arrange([Step(1), task with { Predecessors = [next.Id] }, next], [], []));
        Assert.Throws<CustomerException>(() => WorkCalendar.Arrange([task with { Earliest = DateOnly.MaxValue }, next], [], []));
        Assert.Throws<CustomerException>(() => WorkCalendar.Arrange([task, next with { Done = true }], [], []));
    }

    [Fact]
    public void SchedulingLongChainsDoesNotDependOnCallStackDepth()
    {
        var tasks = new List<WorkTask> { Step(1) };
        for (var i = 0; i < 10_000; i++) tasks.Add(Step(1, tasks[^1].Id));
        var last = WorkCalendar.Arrange(tasks.ToArray(), [], [])[^1];
        Assert.Equal(tasks[0].Earliest.AddDays(10_000), last.Start);
        Assert.Equal(last.End, last.Start);
    }
}
