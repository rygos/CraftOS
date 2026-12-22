using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public class WorkingTimeProjectionTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    private static readonly TimeSpan Tick = TimeSpan.FromTicks(1);
    private static readonly WorkingTimeProfile Profile = new(
        Start, Start.AddHours(6), TimeSpan.FromMinutes(110),
        CreditWork: true, CreditTravel: true, CreditBreak: false,
        MaximumPerShift: Hour * 2, MinimumRest: Hour);
    private static readonly DateTimeOffset Midnight = new(2027, 1, 5, 0, 0, 0, Hour);
    private static readonly WorkingTimeProfile BerlinDay = Profile with
    {
        ValidFrom = Midnight, ValidUntil = Midnight.AddDays(1), Target = Hour * 2, MinimumRest = Hour * 10
    };

    private static TimeShift Work(DateTimeOffset start, DateTimeOffset end) =>
        new(start, end, [new(TimeKind.Work, start, end)]);

    [Fact]
    public void CreditChoicesDoNotChangeRecordedKindsOrInternalGaps()
    {
        TimeShift shift = new(Start, Start.AddHours(3),
        [
            new(TimeKind.Work, Start.AddMinutes(60), Start.AddMinutes(150)),
            new(TimeKind.Break, Start.AddMinutes(35), Start.AddMinutes(50)),
            new(TimeKind.Travel, Start.AddMinutes(5), Start.AddMinutes(35))
        ]);

        var balance = WorkingTimeProjection.Evaluate(Profile, [shift]);
        Assert.Equal(new TimeTotals(TimeSpan.FromMinutes(90), TimeSpan.FromMinutes(30),
            TimeSpan.FromMinutes(15), TimeSpan.Zero), balance.Recorded);
        Assert.Equal(TimeSpan.FromMinutes(45), balance.Gaps);
        Assert.Equal(Hour * 2, balance.Credited);
        Assert.Equal(Profile.Target, balance.Target);
        Assert.Equal(TimeSpan.FromMinutes(10), balance.Difference);
        Assert.Equal(balance.Difference, balance.Overtime);
        Assert.Empty(balance.Warnings);

        var other = WorkingTimeProjection.Evaluate(Profile with
            { CreditTravel = false, CreditBreak = true }, [shift]);
        Assert.Equal(balance.Recorded, other.Recorded);
        Assert.Equal(balance.Gaps, other.Gaps);
        Assert.Equal(TimeSpan.FromMinutes(105), other.Credited);
        Assert.Equal(TimeSpan.FromMinutes(-5), other.Difference);
        Assert.Equal(TimeSpan.Zero, other.Overtime);
        Assert.Empty(other.Warnings);

        var travelOnly = WorkingTimeProjection.Evaluate(Profile with { CreditWork = false }, [shift]);
        Assert.Equal(TimeSpan.FromMinutes(30), travelOnly.Credited);
    }

    [Fact]
    public void EqualLimitsAndExactProfileBoundsProduceNoWarnings()
    {
        var profile = Profile with { ValidUntil = Start.AddHours(5), Target = Hour * 4 };
        var result = WorkingTimeProjection.Evaluate(profile,
            [Work(Start.AddHours(3), profile.ValidUntil), Work(Start, Start.AddHours(2))]);
        Assert.Empty(result.Warnings);
        Assert.Equal(TimeSpan.Zero, result.Gaps);
        Assert.Equal(TimeSpan.Zero, result.Difference);
        Assert.Equal(TimeSpan.Zero, result.Overtime);
    }

    [Fact]
    public void ShiftLimitFollowsCreditedKindsAndRestUsesWholeShiftBounds()
    {
        var end = Start + Hour * 2;
        TimeShift first = new(Start, end,
        [
            new(TimeKind.Work, Start, Start + Hour),
            new(TimeKind.Travel, Start + Hour, Start + Hour + Tick)
        ]);
        var next = Work(end + Tick, end + Hour);
        var profile = Profile with { MaximumPerShift = Hour };
        var result = WorkingTimeProjection.Evaluate(profile, [first, next]);
        Assert.Equal(Hour - Tick, result.Gaps);
        var rest = new TimeWarning(TimeWarningKind.MinimumRest, end, next.Start, Tick, Hour);
        Assert.Equal(new TimeWarning[]
        {
            new(TimeWarningKind.MaximumPerShift, Start, end, Hour + Tick, Hour),
            rest
        }, result.Warnings);

        var withoutTravel = WorkingTimeProjection.Evaluate(profile with { CreditTravel = false }, [first, next]);
        Assert.Equal(rest, Assert.Single(withoutTravel.Warnings));
    }

    [Fact]
    public void EachExcessAndShortRestIsReportedInInstantOrderEvenForOneTick()
    {
        var firstEnd = Start.AddHours(2) + Tick;
        var nextStart = Start.AddHours(3);
        var nextEnd = Start.AddHours(5) + Tick;
        var result = WorkingTimeProjection.Evaluate(Profile,
        [
            Work(nextEnd, Profile.ValidUntil),
            Work(nextStart, nextEnd),
            Work(Start, firstEnd)
        ]);

        Assert.Equal(TimeSpan.Zero, result.Gaps);
        Assert.Equal(Hour * 5 + Tick, result.Credited);
        Assert.Equal(new TimeWarning[]
        {
            new(TimeWarningKind.MaximumPerShift, Start, firstEnd, Hour * 2 + Tick, Hour * 2),
            new(TimeWarningKind.MinimumRest, firstEnd, nextStart, Hour - Tick, Hour),
            new(TimeWarningKind.MaximumPerShift, nextStart, nextEnd, Hour * 2 + Tick, Hour * 2),
            new(TimeWarningKind.MinimumRest, nextEnd, nextEnd, TimeSpan.Zero, Hour)
        }, result.Warnings);
    }

    [Fact]
    public void PriorShiftAffectsOnlyRestBeforeTheFirstShift()
    {
        var evening = new DateTimeOffset(2027, 1, 4, 20, 0, 0, TimeSpan.Zero);
        var morning = new DateTimeOffset(2027, 1, 5, 6, 0, 0, TimeSpan.Zero);
        var prior = Work(evening, evening + Hour * 2);
        var early = Work(morning, morning + Hour * 2);
        var result = WorkingTimeProjection.Evaluate(BerlinDay, [early], prior.End);
        Assert.Equal(new TimeWarning(TimeWarningKind.MinimumRest, prior.End, early.Start,
            Hour * 8, Hour * 10), Assert.Single(result.Warnings));
        Assert.Equal(new TimeTotals(Hour * 2, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero), result.Recorded);
        Assert.Equal(TimeSpan.Zero, result.Gaps);
        Assert.Equal(Hour * 2, result.Credited);
        Assert.Equal(Hour * 2, result.Target);
        Assert.Equal(TimeSpan.Zero, result.Difference);

        Assert.Empty(WorkingTimeProjection.Evaluate(BerlinDay, [early]).Warnings);
        Assert.Empty(WorkingTimeProjection.Evaluate(BerlinDay, [early], null).Warnings);
        var later = Work(early.End, early.End.AddHours(2));
        Assert.Empty(WorkingTimeProjection.Evaluate(BerlinDay, [later], prior.End).Warnings);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void CorrectedPriorEndIsComparedAtTickPrecision(int restDelta)
    {
        var start = Start.AddDays(1);
        var shift = Work(start, start + Hour);
        var priorEnd = start - BerlinDay.MinimumRest;
        var corrected = priorEnd.AddTicks(-restDelta);
        var result = WorkingTimeProjection.Evaluate(BerlinDay, [shift], corrected);
        if (restDelta < 0)
            Assert.Equal(new TimeWarning(TimeWarningKind.MinimumRest, corrected, start,
                Hour * 10 - Tick, Hour * 10), Assert.Single(result.Warnings));
        else
            Assert.Empty(result.Warnings);
        Assert.Empty(WorkingTimeProjection.Evaluate(BerlinDay, [shift], priorEnd).Warnings);
    }

    [Fact]
    public void PriorEndAtProfileBoundaryAppliesOnceInChronologicalOrder()
    {
        var first = Work(Midnight, Midnight + Hour);
        var second = Work(first.End + Hour, first.End + Hour * 2);
        var result = WorkingTimeProjection.Evaluate(BerlinDay, [second, first], Midnight.ToUniversalTime());
        Assert.Equal(new TimeWarning[]
        {
            new(TimeWarningKind.MinimumRest, Midnight.ToUniversalTime(), Midnight.ToUniversalTime(),
                TimeSpan.Zero, Hour * 10),
            new(TimeWarningKind.MinimumRest, first.End.ToUniversalTime(), second.Start.ToUniversalTime(),
                Hour, Hour * 10)
        }, result.Warnings);
    }

    [Fact]
    public void PriorEndCannotReplaceAShiftOrHideWorkInsideThePeriod()
    {
        Assert.Throws<ArgumentException>("shifts", () => WorkingTimeProjection.Evaluate(BerlinDay, [], Midnight));
        var first = Work(Midnight + Hour, Midnight + Hour * 2);
        foreach (var invalid in new[] { DateTimeOffset.MinValue, Midnight + Tick, first.Start + Tick })
            Assert.Throws<ArgumentException>("priorShiftEnd", () =>
                WorkingTimeProjection.Evaluate(BerlinDay, [first], invalid));
    }

    [Fact]
    public void OneTickAcrossMidnightSurvivesTargetComparison()
    {
        var midnight = new DateTimeOffset(2027, 1, 5, 0, 0, 0, TimeSpan.FromHours(1));
        var profile = Profile with { ValidFrom = midnight - Tick, ValidUntil = midnight, Target = TimeSpan.Zero };
        var result = WorkingTimeProjection.Evaluate(profile, [Work(midnight - Tick, midnight)]);
        Assert.Equal(Tick, result.Recorded.Work);
        Assert.Equal(Tick, result.Overtime);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData(3, 28, 1, 1, 3, 2)]
    [InlineData(10, 31, 2, 2, 2, 1)]
    public void BerlinClockChangesUseElapsedTimeForWorkAndRest(
        int month, int day, int startHour, int startOffset, int endHour, int endOffset)
    {
        var start = new DateTimeOffset(2027, month, day, startHour, 30, 0, TimeSpan.FromHours(startOffset));
        var end = new DateTimeOffset(2027, month, day, endHour, 30, 0, TimeSpan.FromHours(endOffset));
        var profile = Profile with
        {
            ValidFrom = start.ToUniversalTime(), ValidUntil = end.ToUniversalTime() + Hour + Hour,
            Target = Hour * 2, MaximumPerShift = Hour - Tick, MinimumRest = Hour + Tick
        };

        var work = WorkingTimeProjection.Evaluate(profile, [Work(start, end)]);
        Assert.Equal(Hour, work.Credited);
        var warning = Assert.Single(work.Warnings);
        Assert.True(start.ToUniversalTime().EqualsExact(warning.StartUtc));
        Assert.True(end.ToUniversalTime().EqualsExact(warning.EndUtc));

        var rest = WorkingTimeProjection.Evaluate(profile with { ValidFrom = start - Hour, MaximumPerShift = Hour },
            [Work(start - Hour, start), Work(end, end + Hour)]);
        Assert.Equal(TimeSpan.Zero, rest.Difference);
        Assert.Equal(new TimeWarning(TimeWarningKind.MinimumRest, start.ToUniversalTime(),
            end.ToUniversalTime(), Hour, Hour + Tick), Assert.Single(rest.Warnings));

        var next = Profile with { ValidFrom = end, ValidUntil = end + Hour, Target = Hour };
        Assert.Empty(WorkingTimeProjection.Evaluate(next, [Work(end, end + Hour)], start).Warnings);
        var across = WorkingTimeProjection.Evaluate(next with { MinimumRest = Hour + Tick },
            [Work(end, end + Hour)], start);
        var boundary = Assert.Single(across.Warnings);
        Assert.Equal(Assert.Single(rest.Warnings), boundary);
        Assert.True(start.ToUniversalTime().EqualsExact(boundary.StartUtc));
        Assert.True(end.ToUniversalTime().EqualsExact(boundary.EndUtc));
    }

    [Fact]
    public void MissingOrInconsistentProfileCannotYieldABalance()
    {
        var shift = Work(Start, Start + Hour);
        Assert.Throws<ArgumentNullException>("profile", () => WorkingTimeProjection.Evaluate(null!, [shift]));
        WorkingTimeProfile[] invalid =
        [
            Profile with { ValidUntil = Start },
            Profile with { ValidFrom = Profile.ValidUntil + Tick },
            Profile with { Target = -Tick },
            Profile with { Target = Hour * 6 + Tick },
            Profile with { CreditWork = false, CreditTravel = false },
            Profile with { MaximumPerShift = TimeSpan.Zero },
            Profile with { MinimumRest = -Tick }
        ];
        foreach (var profile in invalid)
            Assert.Throws<ArgumentException>("profile", () => WorkingTimeProjection.Evaluate(profile, [shift]));
    }

    [Fact]
    public void NoPartialBalanceForMissingCoverageOverlapOrUnsupportedEntries()
    {
        var shift = Work(Start, Start + Hour);
        Assert.Throws<ArgumentException>("shifts", () => WorkingTimeProjection.Evaluate(Profile, []));
        TimeShift[] invalid =
        [
            Work(Start - Tick, Start),
            Work(Profile.ValidUntil - Tick, Profile.ValidUntil + Tick),
            Work(shift.End - Tick, shift.End + Hour),
            new(shift.End, shift.End + Hour, []),
            new(shift.End, shift.End + Hour, [new(TimeKind.Order, shift.End, shift.End + Hour)])
        ];
        foreach (var next in invalid)
            Assert.Throws<ArgumentException>("shifts", () => WorkingTimeProjection.Evaluate(Profile, [shift, next]));
    }

    [Fact]
    public void InvalidPauseOrActivityFailsTheExistingIntervalChecks()
    {
        TimeInterval[] invalid =
        [
            new(TimeKind.Work, Start + Tick, Start),
            new(TimeKind.Travel, Start, Start),
            new(TimeKind.Break, Start, Start + Hour + Tick)
        ];
        foreach (var interval in invalid)
            Assert.Throws<ArgumentException>("intervals", () =>
                WorkingTimeProjection.Evaluate(Profile, [new(Start, Start + Hour, [interval])]));
    }
}
