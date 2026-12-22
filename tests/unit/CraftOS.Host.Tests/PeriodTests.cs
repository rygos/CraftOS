using CraftOS.Context;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PeriodTests
{
    private static readonly DateTimeOffset Boundary = new(2027, 2, 1, 0, 0, 0, TimeSpan.FromHours(1));
    private static readonly DateTimeOffset Later = new(2028, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimesheetKey Key = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    [Fact]
    public void OnlyCompleteBerlinMonthsCanBeSubmittedAtTheExactBoundary()
    {
        Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() =>
            PeriodRange.Closed("2027-01", Boundary.AddTicks(-1))).Failure);
        var january = PeriodRange.Closed("2027-01", Boundary);
        Assert.Equal(Boundary.UtcTicks, january.End);
        Assert.Equal(january.End, PeriodRange.Closed("2027-02", Later).Start);
        foreach (var month in new[] { "2027-1", "2027-13", "2027-01-01", "0001-01", "9999-12" })
            Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() => PeriodRange.Closed(month, Later)).Failure);
    }

    [Theory]
    [InlineData("2027-03", 743)]
    [InlineData("2027-10", 745)]
    public void EachMidnightHasItsOwnOffset(string month, int hours)
    {
        var range = PeriodRange.Closed(month, Later);
        Assert.Equal(TimeSpan.FromHours(hours).Ticks, range.End - range.Start);
        var start = new DateTimeOffset(range.Start, TimeSpan.Zero);
        var end = new DateTimeOffset(range.End, TimeSpan.Zero);
        var shift = new RecordedShift(Key, start, end, [new(TimeKind.Work, start, end)]);
        var clipped = PeriodRules.Clip(range, new(shift, shift, 0), []);
        Assert.Equal((range.End - range.Start).ToString(System.Globalization.CultureInfo.InvariantCulture),
            PeriodRules.Snapshot([clipped]).Report.TotalsTicks.Work);
    }

    [Fact]
    public void OneSourceAndAssignmentSpanTwoMonthsWithoutDoubleCountingTheBoundaryTick()
    {
        var start = Boundary.AddMinutes(-30);
        var end = Boundary.AddMinutes(15);
        var original = new RecordedShift(Key, start, Boundary.AddMinutes(-5),
            [new(TimeKind.Work, start, Boundary.AddMinutes(-5))]);
        var state = new VersionedShift(original, CorrectionRules.Apply(original, end.UtcTicks), 1, Guid.NewGuid());
        var assignment = new PeriodAllocation(Guid.NewGuid(), Boundary.UtcTicks - 1, Boundary.UtcTicks + 1);
        var january = PeriodRules.Clip(PeriodRange.Closed("2027-01", Later), state, [assignment]);
        var february = PeriodRules.Clip(PeriodRange.Closed("2027-02", Later), state, [assignment]);
        Assert.Equal(Boundary.UtcTicks, january.End);
        Assert.Equal(january.End, february.Start);
        Assert.Equal(assignment with { End = january.End }, Assert.Single(january.Allocations));
        Assert.Equal(assignment with { Start = february.Start }, Assert.Single(february.Allocations));
        foreach (var part in new[] { january, february })
        {
            Assert.Equal(Key.Id, part.Sheet);
            Assert.Equal(1, part.Version);
            Assert.Equal(state.CorrectionId, part.CorrectionId);
            Assert.Equal(0, Assert.Single(part.Activities).Position);
        }
        Assert.Equal("18000000000", PeriodRules.Snapshot([january]).Report.TotalsTicks.Work);
        Assert.Equal("9000000000", PeriodRules.Snapshot([february]).Report.TotalsTicks.Work);
        Assert.Empty(PeriodRules.Clip(PeriodRange.Closed("2027-02", Later), state,
            [assignment with { End = Boundary.UtcTicks }]).Allocations);
    }

    [Fact]
    public void GapsAreOnlyInsideShiftsAndAssignmentsNeverChangeTheReportedKinds()
    {
        var t = Boundary;
        var shift = new RecordedShift(Key, t, t.AddSeconds(5).AddTicks(1),
        [
            new(TimeKind.Break, t.AddSeconds(4), t.AddSeconds(5)),
            new(TimeKind.Work, t.AddSeconds(1), t.AddSeconds(2)),
            new(TimeKind.Travel, t.AddSeconds(3), t.AddSeconds(4))
        ]);
        var range = PeriodRange.Closed("2027-02", Later);
        var state = new VersionedShift(shift, shift, 0);
        var assignment = new PeriodAllocation(Guid.NewGuid(), t.AddSeconds(1).UtcTicks, t.AddSeconds(2).UtcTicks);
        var part = PeriodRules.Clip(range, state, [assignment]);
        Assert.Equal(new[] { 1, 2, 0 }, part.Activities.Select(i => i.Position));
        var later = new RecordedShift(Key with { Id = Guid.NewGuid() }, t.AddDays(1), t.AddDays(1).AddSeconds(1),
            [new(TimeKind.Work, t.AddDays(1), t.AddDays(1).AddSeconds(1))]);
        var next = PeriodRules.Clip(range, new(later, later, 0), []);
        var snapshot = PeriodRules.Snapshot([part, next]);
        Assert.Equal(new PeriodDurations("20000000", "10000000", "10000000", "20000001"), snapshot.Report.TotalsTicks);
        Assert.Equal(new[] { "Gap", "Work", "Gap", "Travel", "Break", "Gap", "Work" },
            snapshot.Report.Intervals.Select(i => i.Kind));
        var unassigned = PeriodRules.Snapshot([PeriodRules.Clip(range, state, []), next]);
        Assert.NotEqual(unassigned.SourceKey, snapshot.SourceKey);
        Assert.Equal(unassigned.Report.Intervals, snapshot.Report.Intervals);
        Assert.Equal(unassigned.Report.TotalsTicks, snapshot.Report.TotalsTicks);
        Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() =>
            PeriodRules.Clip(range, state, [assignment with { End = assignment.End + 1 }])).Failure);
    }
}
