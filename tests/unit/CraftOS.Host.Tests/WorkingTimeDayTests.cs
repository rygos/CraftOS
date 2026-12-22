using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public class WorkingTimeDayTests
{
    private static readonly DateOnly Monday = new(2027, 1, 4);
    private static readonly DateTimeOffset Start = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Tick = TimeSpan.FromTicks(1);
    private static TimeSpan Minutes(int minutes) => TimeSpan.FromMinutes(minutes);
    private static readonly DayModel Model = new(Monday, null, Minutes(110),
        new(true, true, false, Minutes(110), Minutes(600)));

    private static TimeShift Work(DateTimeOffset start, DateTimeOffset end) =>
        new(start, end, [new(TimeKind.Work, start, end)]);

    [Fact]
    public void CreditControlsBothBalanceAndMaximumButNeverChangesRawActivity()
    {
        TimeShift shift = new(Start, Start.AddHours(3),
        [
            new(TimeKind.Work, Start.AddMinutes(60), Start.AddMinutes(150)),
            new(TimeKind.Break, Start.AddMinutes(35), Start.AddMinutes(50)),
            new(TimeKind.Travel, Start.AddMinutes(5), Start.AddMinutes(35))
        ]);
        var journey = WorkingTimeDay.Evaluate(Monday, [Model], [shift], null);
        Assert.Equal(DayBalanceStatus.Available, journey.Status);
        Assert.Equal(new TimeTotals(Minutes(90), Minutes(30), Minutes(15), TimeSpan.Zero), journey.Recorded);
        Assert.Equal(Minutes(45), journey.Gaps);
        Assert.Equal(Minutes(110), journey.Target);
        Assert.Equal(Minutes(120), journey.Credited);
        Assert.Equal(Minutes(10), journey.Difference);
        Assert.Equal(Minutes(10), journey.Overtime);
        var check = Assert.Single(journey.Shifts);
        Assert.False(check.PredecessorKnown);
        Assert.Equal(new TimeWarning(TimeWarningKind.MaximumPerShift, Start, shift.End, Minutes(120), Minutes(110)),
            Assert.Single(check.Warnings));

        var alternate = Model with { Rules = Model.Rules with { CreditTravel = false, CreditBreak = true } };
        var pause = WorkingTimeDay.Evaluate(Monday, [alternate], [shift], null);
        Assert.Equal(journey.Recorded, pause.Recorded);
        Assert.Equal(journey.Gaps, pause.Gaps);
        Assert.Equal(Minutes(105), pause.Credited);
        Assert.Equal(Minutes(-5), pause.Difference);
        Assert.Equal(TimeSpan.Zero, pause.Overtime);
        Assert.Empty(Assert.Single(pause.Shifts).Warnings);
    }

    [Fact]
    public void PriorEffectiveEndCrossesReportAndModelBoundaryWithoutAddingPriorHours()
    {
        var tuesday = Monday.AddDays(1);
        var priorEnd = Start.AddHours(14); // 04.01. 22:00 UTC
        var model = Model with { From = tuesday, Target = Minutes(120),
            Rules = Model.Rules with { MaximumPerShift = Minutes(120) } };
        Assert.Equal(priorEnd.AddHours(1), WorkingTimeDay.Window(tuesday).Start);

        WorkingDayResult At(int hour, long correction = 0)
        {
            var start = Start.AddDays(1).AddHours(hour - 8);
            return WorkingTimeDay.Evaluate(tuesday, [model],
                [Work(start, start.AddHours(2))], priorEnd.AddTicks(correction));
        }

        var early = At(6);
        Assert.Equal(Minutes(120), early.Recorded.Work);
        Assert.Equal(TimeSpan.Zero, early.Difference);
        var check = Assert.Single(early.Shifts);
        Assert.True(check.PredecessorKnown);
        Assert.Equal(new TimeWarning(TimeWarningKind.MinimumRest, priorEnd, priorEnd.AddHours(8),
            Minutes(480), Minutes(600)), Assert.Single(check.Warnings));
        Assert.Empty(Assert.Single(At(8).Shifts).Warnings);
        Assert.Empty(Assert.Single(At(8, -1).Shifts).Warnings);
        Assert.Equal(Minutes(600) - Tick, Assert.Single(Assert.Single(At(8, 1).Shifts).Warnings).Actual);
    }

    [Fact]
    public void ActualAdjacentShiftsProduceZeroRestEvenWithInternalGapsAndUncreditedKinds()
    {
        var join = Start.AddHours(2);
        TimeShift first = new(Start, join, [new(TimeKind.Break, Start, Start.AddMinutes(10))]);
        var day = WorkingTimeDay.Evaluate(Monday, [Model], [Work(join, join + Tick), first], null);
        Assert.Equal(Minutes(110), day.Gaps);
        Assert.Equal(Tick, day.Credited);
        var rest = Assert.Single(day.Shifts.SelectMany(s => s.Warnings));
        Assert.Equal(new TimeWarning(TimeWarningKind.MinimumRest, join, join, TimeSpan.Zero, Minutes(600)), rest);
    }

    [Fact]
    public void MidnightSplitsActivityToTheTickAndChecksTheOriginalShiftOnly()
    {
        var midnight = WorkingTimeDay.Window(Monday).End;
        var shift = Work(midnight - Minutes(110), midnight + Tick);
        var first = Model with { UntilExclusive = Monday.AddDays(1) };
        var second = Model with { From = Monday.AddDays(1), Target = TimeSpan.Zero };
        var before = WorkingTimeDay.Evaluate(Monday, [second, first], [shift], null);
        var after = WorkingTimeDay.Evaluate(Monday.AddDays(1), [first, second], [shift], null);
        Assert.Equal(Minutes(110), before.Credited);
        Assert.Equal(Tick, after.Recorded.Work);
        Assert.Equal(Tick, after.Overtime);
        foreach (var result in new[] { before, after })
        {
            var check = Assert.Single(result.Shifts);
            Assert.True(check.RulesClear);
            Assert.False(check.PredecessorKnown);
            Assert.Equal(new TimeWarning(TimeWarningKind.MaximumPerShift, shift.Start, shift.End,
                Minutes(110) + Tick, Minutes(110)), Assert.Single(check.Warnings));
        }
        var endingAtMidnight = Work(shift.Start, midnight);
        var atBoundary = WorkingTimeDay.Evaluate(Monday, [first], [endingAtMidnight], null);
        Assert.True(Assert.Single(atBoundary.Shifts).RulesClear);
        Assert.Empty(Assert.Single(atBoundary.Shifts).Warnings);
    }

    [Fact]
    public void ChangedOrIncompleteRulesNeverYieldAFalseAllClearOrAnArbitraryLimit()
    {
        var midnight = WorkingTimeDay.Window(Monday).End;
        var shift = Work(midnight.AddHours(-1), midnight.AddHours(2));
        var first = Model with { UntilExclusive = Monday.AddDays(1) };
        var second = Model with { From = Monday.AddDays(1),
            Rules = Model.Rules with { CreditTravel = false } };
        foreach (var models in new DayModel[][] { [first], [first, second], [Model, second] })
        {
            var result = WorkingTimeDay.Evaluate(Monday, models, [shift], null);
            Assert.Equal(Minutes(60), result.Credited);
            var check = Assert.Single(result.Shifts);
            Assert.False(check.RulesClear);
            Assert.Empty(check.Warnings);
        }
    }

    [Theory]
    [InlineData(3, 28, 23)]
    [InlineData(10, 31, 25)]
    public void BothBerlinMidnightsAreResolvedIndependently(int month, int date, int hours)
    {
        var day = new DateOnly(2027, month, date);
        var (start, end) = WorkingTimeDay.Window(day);
        Assert.Equal(TimeSpan.FromHours(hours), end - start);
        Assert.Equal(day, WorkingTimeDay.LocalDate(start));
        Assert.Equal(day, WorkingTimeDay.LocalDate(end - Tick));
        Assert.Equal(day.AddDays(1), WorkingTimeDay.LocalDate(end));
        var shift = Work(start - Tick, end + Tick);
        var full = WorkingTimeDay.Evaluate(day, [Model], [shift], null);
        Assert.Equal(TimeSpan.FromHours(hours), full.Credited);
        Assert.Equal(end - start + Tick + Tick, Assert.Single(Assert.Single(full.Shifts).Warnings).Actual);
        var hour = new DateTimeOffset(2027, month, date, 0, 30, 0, TimeSpan.Zero);
        Assert.Equal(Minutes(60), WorkingTimeDay.Evaluate(day, [Model],
            [Work(hour, hour.AddHours(1))], null).Recorded.Work);
        var high = Model with { Target = Minutes(1440) };
        Assert.Equal(hours == 23 ? DayBalanceStatus.UnreachableTarget : DayBalanceStatus.Available,
            WorkingTimeDay.Evaluate(day, [high], [shift], null).Status);
    }

    [Fact]
    public void MissingOrAmbiguousModelAndMissingActivityGiveNoBalance()
    {
        var shift = Work(Start, Start + Tick);
        var missing = WorkingTimeDay.Evaluate(Monday, [], [shift], null);
        var ambiguous = WorkingTimeDay.Evaluate(Monday, [Model, Model], [shift], null);
        var empty = WorkingTimeDay.Evaluate(Monday, [Model], [], null);
        Assert.Equal(DayBalanceStatus.MissingModel, missing.Status);
        Assert.Equal(DayBalanceStatus.AmbiguousModel, ambiguous.Status);
        Assert.Equal(DayBalanceStatus.NoActivity, empty.Status);
        Assert.Equal(Tick, missing.Recorded.Work);
        Assert.Equal(Tick, ambiguous.Recorded.Work);
        Assert.Null(missing.Target);
        Assert.Null(ambiguous.Target);
        Assert.Equal(Minutes(110), empty.Target);
        foreach (var result in new[] { missing, ambiguous, empty })
        {
            Assert.Null(result.Credited);
            Assert.Null(result.Difference);
            Assert.Null(result.Overtime);
        }
        var onlyBreak = new TimeShift(Start, Start + Tick, [new(TimeKind.Break, Start, Start + Tick)]);
        Assert.Equal(TimeSpan.Zero, WorkingTimeDay.Evaluate(Monday, [Model], [onlyBreak], null).Credited);
    }

    [Fact]
    public void InvalidAndOutOfWindowInputsFailBeforeAResultIsReturned()
    {
        var shift = Work(Start, Start.AddHours(1));
        var (from, until) = WorkingTimeDay.Window(Monday);
        foreach (var shifts in new TimeShift[][]
        {
            [shift, shift], [Work(until, until + Tick)], [Work(from - Tick, from)], [new(Start, shift.End, [])],
            [new(Start, shift.End, [new(TimeKind.Order, Start, shift.End)])]
        }) Assert.Throws<ArgumentException>(() => WorkingTimeDay.Evaluate(Monday, [Model], shifts, null));
        Assert.Throws<ArgumentException>(() => WorkingTimeDay.Evaluate(Monday, [Model], [shift], from + Tick));
        Assert.Throws<ArgumentException>(() => WorkingTimeDay.Evaluate(Monday, [Model], [Work(from - Tick, from + Tick)], from));
        Assert.Throws<ArgumentException>(() => WorkingTimeDay.Evaluate(Monday,
            [Model with { UntilExclusive = Monday }], [shift], null));
    }
}
