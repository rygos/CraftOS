using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public class TimeTrackingTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    private static TimeInterval Segment(TimeKind kind, int from, int to) =>
        new(kind, Start.AddMinutes(from), Start.AddMinutes(to));

    [Fact]
    public void UnsortedActivitiesAndOrderAllocationsHaveSeparateTotals()
    {
        var totals = ShiftIntervals.Summarize(Start, Start.AddHours(4),
        [
            Segment(TimeKind.Order, 90, 120),
            Segment(TimeKind.Travel, 0, 30),
            Segment(TimeKind.Break, 120, 135),
            Segment(TimeKind.Work, 135, 240),
            Segment(TimeKind.Order, 45, 90),
            Segment(TimeKind.Work, 30, 120)
        ]);

        Assert.Equal(TimeSpan.FromMinutes(195), totals.Work);
        Assert.Equal(TimeSpan.FromMinutes(30), totals.Travel);
        Assert.Equal(TimeSpan.FromMinutes(15), totals.Break);
        Assert.Equal(TimeSpan.FromMinutes(75), totals.Order);
    }

    [Fact]
    public void GapsDoNotBecomeWorkAndOrderTimeDoesNotIncreaseIt()
    {
        var totals = ShiftIntervals.Summarize(Start, Start.AddHours(3),
        [
            Segment(TimeKind.Work, 0, 30), Segment(TimeKind.Work, 90, 180),
            Segment(TimeKind.Order, 90, 180)
        ]);
        Assert.Equal(TimeSpan.FromHours(2), totals.Work);
        Assert.Equal(TimeSpan.FromMinutes(90), totals.Order);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void EndMustFollowStartEvenWithADifferentOffset(int minutes)
    {
        var end = Start.AddMinutes(minutes).ToOffset(TimeSpan.FromHours(2));
        Assert.Throws<ArgumentException>("shiftEnd", () => ShiftIntervals.Summarize(Start, end, []));
        var error = Assert.Throws<ArgumentException>("intervals", () =>
            ShiftIntervals.Summarize(Start, Start.AddHours(1), [new(TimeKind.Work, Start, end)]));
        Assert.Contains("Intervallende", error.Message);
    }

    [Theory]
    [InlineData(-5, 5)]
    [InlineData(55, 70)]
    [InlineData(60, 70)]
    [InlineData(-5, 70)]
    public void BreakMustBeFullyCoveredByTheShift(int from, int to)
    {
        var error = Assert.Throws<ArgumentException>("intervals", () =>
            ShiftIntervals.Summarize(Start, Start.AddHours(1), [Segment(TimeKind.Break, from, to)]));
        Assert.Contains("Schicht", error.Message);
    }

    [Theory]
    [InlineData(TimeKind.Work, TimeKind.Work)]
    [InlineData(TimeKind.Travel, TimeKind.Work)]
    [InlineData(TimeKind.Work, TimeKind.Break)]
    [InlineData(TimeKind.Break, TimeKind.Travel)]
    [InlineData(TimeKind.Order, TimeKind.Order)]
    public void EvenOneTickOfOverlapInTheSameLaneIsRejected(TimeKind first, TimeKind second)
    {
        var boundary = Start.AddMinutes(30).ToOffset(TimeSpan.FromHours(1));
        var error = Assert.Throws<ArgumentException>("intervals", () =>
            ShiftIntervals.Summarize(Start, Start.AddHours(1),
            [
                new(second, boundary.AddTicks(-1), Start.AddHours(1)),
                Segment(first, 0, 30)
            ]));
        Assert.Contains("überschneiden", error.Message);
    }

    [Fact]
    public void AdjacentInstantsAcrossMidnightPreserveTickPrecision()
    {
        var midnight = Start.Date.AddDays(1);
        var boundary = new DateTimeOffset(midnight, TimeSpan.Zero);
        var end = boundary.AddTicks(1);
        var totals = ShiftIntervals.Summarize(boundary.AddMinutes(-10), end,
        [
            new(TimeKind.Work, boundary.AddMinutes(-10), boundary),
            new(TimeKind.Travel, boundary.ToOffset(TimeSpan.FromHours(2)), end)
        ]);
        Assert.Equal(TimeSpan.FromMinutes(10), totals.Work);
        Assert.Equal(TimeSpan.FromTicks(1), totals.Travel);
    }

    [Fact]
    public void SpringForwardCountsElapsedTimeAcrossTheMissingHour()
    {
        var start = new DateTimeOffset(2027, 3, 28, 1, 30, 0, TimeSpan.FromHours(1));
        var end = new DateTimeOffset(2027, 3, 28, 3, 30, 0, TimeSpan.FromHours(2));
        var totals = ShiftIntervals.Summarize(start, end, [new(TimeKind.Work, start, end)]);
        Assert.Equal(TimeSpan.FromHours(1), totals.Work);
    }

    [Fact]
    public void FallBackDistinguishesTheTwoOccurrencesOfTheSameClockTime()
    {
        var start = new DateTimeOffset(2027, 10, 31, 2, 30, 0, TimeSpan.FromHours(2));
        var end = new DateTimeOffset(2027, 10, 31, 2, 30, 0, TimeSpan.FromHours(1));
        var totals = ShiftIntervals.Summarize(start, end, [new(TimeKind.Work, start, end)]);
        Assert.Equal(TimeSpan.FromHours(1), totals.Work);
    }

    [Fact]
    public void UnknownKindIsRejected() =>
        Assert.Throws<ArgumentOutOfRangeException>("intervals", () =>
            ShiftIntervals.Summarize(Start, Start.AddHours(1), [Segment((TimeKind)99, 0, 15)]));
}
