using CraftOS.Scheduling;
using Xunit;

namespace CraftOS.Host.Tests;

public class RouteSequenceTests
{
    private static readonly DateTimeOffset Eight = new(2031, 4, 17, 8, 0, 0, TimeSpan.Zero);
    private static readonly RouteStop A = new(Id(1), Eight, Eight.AddMinutes(30), TimeSpan.FromMinutes(15));
    private static readonly RouteStop B = new(Id(2), Eight.AddMinutes(30), Eight.AddMinutes(105), TimeSpan.FromMinutes(15));
    private static readonly RouteStop C = B with { Id = Id(3) };

    private static Guid Id(int value) => new(value, 0, 0, new byte[8]);

    private static Dictionary<(Guid, Guid), TimeSpan?> Matrix() => new()
    {
        [(A.Id, B.Id)] = TimeSpan.FromMinutes(30), [(A.Id, C.Id)] = TimeSpan.FromMinutes(5),
        [(B.Id, A.Id)] = TimeSpan.FromMinutes(25), [(B.Id, C.Id)] = TimeSpan.FromMinutes(20),
        [(C.Id, A.Id)] = TimeSpan.FromMinutes(25), [(C.Id, B.Id)] = TimeSpan.FromMinutes(10)
    };

    [Fact]
    public void ShortestDriveWaitsTenMinutesAtCWithoutChargingWaitAsTravel()
    {
        var plan = RouteSequence.Find([A, B, C], Matrix());
        Assert.NotNull(plan);
        Assert.Equal(TimeSpan.FromMinutes(15), plan.Travel);
        Assert.Equal(new RouteVisit[]
        {
            new(A.Id, Eight, Eight.AddMinutes(15), TimeSpan.Zero, TimeSpan.Zero),
            new(C.Id, Eight.AddMinutes(30), Eight.AddMinutes(45), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10)),
            new(B.Id, Eight.AddMinutes(55), Eight.AddMinutes(70), TimeSpan.FromMinutes(10), TimeSpan.Zero)
        }, plan.Visits);
    }

    [Fact]
    public void LessDrivingWinsEvenWhenWaitingMakesTheRouteFinishLater()
    {
        var lateC = C with { EarliestStart = Eight.AddMinutes(90).ToOffset(TimeSpan.FromHours(2)) };
        var flexibleB = B with { LatestEnd = Eight.AddMinutes(130) };
        var plan = RouteSequence.Find([A, flexibleB, lateC], Matrix());
        Assert.NotNull(plan);
        Assert.Equal(TimeSpan.FromMinutes(15), plan.Travel);
        Assert.Equal(C.Id, plan.Visits[1].Id);
        Assert.Equal(Eight.AddMinutes(90), plan.Visits[1].StartUtc);
        Assert.Equal(TimeSpan.Zero, plan.Visits[1].StartUtc.Offset);
        Assert.Equal(Eight.AddMinutes(130), plan.Visits[2].EndUtc);
    }

    [Fact]
    public void EarlierDeadlineRequiresFinishingBAtNineBeforeDrivingToC()
    {
        var plan = RouteSequence.Find([C, B with { LatestEnd = Eight.AddHours(1) }, A], Matrix());
        Assert.NotNull(plan);
        Assert.Equal(TimeSpan.FromMinutes(50), plan.Travel);
        Assert.Equal(new RouteVisit[]
        {
            new(A.Id, Eight, Eight.AddMinutes(15), TimeSpan.Zero, TimeSpan.Zero),
            new(B.Id, Eight.AddMinutes(45), Eight.AddHours(1), TimeSpan.FromMinutes(30), TimeSpan.Zero),
            new(C.Id, Eight.AddMinutes(80), Eight.AddMinutes(95), TimeSpan.FromMinutes(20), TimeSpan.Zero)
        }, plan.Visits);
    }

    [Fact]
    public void UnreachableLegExcludesOnlySequencesThatUseIt()
    {
        var matrix = Matrix();
        matrix[(A.Id, C.Id)] = null;
        var plan = RouteSequence.Find([A, B, C], matrix);
        Assert.NotNull(plan);
        Assert.Equal(TimeSpan.FromMinutes(50), plan.Travel);
        Assert.Equal(new[] { A.Id, B.Id, C.Id }, plan.Visits.Select(v => v.Id));

        matrix[(A.Id, B.Id)] = null;
        Assert.Null(RouteSequence.Find([A, B, C], matrix));
    }

    [Fact]
    public void CannotSuggestPartialVisitsOrExceedADeadlineByOneTick()
    {
        var tooEarly = B with { LatestEnd = Eight.AddHours(1).AddTicks(-1) };
        Assert.Null(RouteSequence.Find([A, tooEarly, C], Matrix()));
    }

    [Fact]
    public void MissingOrNegativeDirectedTimeIsInvalidEvenIfReverseIsKnown()
    {
        var matrix = Matrix();
        matrix.Remove((B.Id, A.Id));
        Assert.Throws<ArgumentException>(() => RouteSequence.Find([A, B, C], matrix));
        matrix[(B.Id, A.Id)] = TimeSpan.FromTicks(-1);
        Assert.Throws<ArgumentException>(() => RouteSequence.Find([A, B, C], matrix));
    }

    [Fact]
    public void SixStopsWithExplicitZeroTimesBreakTiesByIdRegardlessOfInputOrder()
    {
        var stops = Enumerable.Range(1, 6).Select(i => A with { Id = Id(i), LatestEnd = Eight.AddHours(2) }).ToArray();
        var matrix = (from x in stops from y in stops where x.Id != y.Id select (x.Id, y.Id))
            .ToDictionary(pair => pair, _ => (TimeSpan?)TimeSpan.Zero);
        var forward = RouteSequence.Find(stops, matrix);
        var reverse = RouteSequence.Find(stops.Reverse().ToArray(), matrix);
        Assert.NotNull(forward);
        Assert.NotNull(reverse);
        Assert.Equal(TimeSpan.Zero, forward.Travel);
        Assert.Equal(stops.Select(s => s.Id), forward.Visits.Select(v => v.Id));
        Assert.Equal(forward.Visits, reverse.Visits);
    }

    [Theory]
    [InlineData(60_000, true)]
    [InlineData(60_100, false)]
    [InlineData(61_000, false)]
    public void OnlySixtySecondsRemainToReachB(int milliseconds, bool fits)
    {
        var duration = TimeSpan.FromMilliseconds(milliseconds);
        var deadline = Eight.AddMinutes(31);
        var plan = RouteSequence.Find([A, B with { EarliestStart = Eight, LatestEnd = deadline }],
            new Dictionary<(Guid, Guid), TimeSpan?> { [(A.Id, B.Id)] = duration, [(B.Id, A.Id)] = null });
        if (!fits)
        {
            Assert.Null(plan);
            return;
        }
        Assert.NotNull(plan);
        Assert.Equal(duration, plan.Travel);
        Assert.Equal(deadline, plan.Visits[1].EndUtc);
    }

    [Fact]
    public void AOneTickDifferenceBeatsAlphabeticalOrderAndKeepsExactWait()
    {
        var matrix = Matrix();
        matrix[(A.Id, B.Id)] = TimeSpan.FromMinutes(5);
        matrix[(B.Id, C.Id)] = TimeSpan.FromMinutes(10);
        matrix[(A.Id, C.Id)] = TimeSpan.FromMinutes(5) - TimeSpan.FromTicks(1);
        var plan = RouteSequence.Find([A, B, C], matrix);
        Assert.NotNull(plan);
        Assert.Equal(C.Id, plan.Visits[1].Id);
        Assert.Equal(TimeSpan.FromMinutes(15) - TimeSpan.FromTicks(1), plan.Travel);
        Assert.Equal(TimeSpan.FromMinutes(10) + TimeSpan.FromTicks(1), plan.Visits[1].Wait);
    }

    [Fact]
    public void RejectsImpossibleDurationsBeforeAddingThemToAnInstant()
    {
        var matrix = Matrix();
        matrix[(A.Id, C.Id)] = TimeSpan.MaxValue;
        matrix[(A.Id, B.Id)] = TimeSpan.MaxValue;
        Assert.Null(RouteSequence.Find([A, B, C], matrix));
        Assert.Null(RouteSequence.Find([A with { Service = TimeSpan.MaxValue }, B, C], Matrix()));
    }

    [Fact]
    public void RejectsInvalidStopsAndBoundsSearchBeforeReadingTheMatrix()
    {
        var matrix = Matrix();
        Assert.Throws<ArgumentOutOfRangeException>(() => RouteSequence.Find([], matrix));
        Assert.Throws<ArgumentOutOfRangeException>(() => RouteSequence.Find([A], matrix));
        var seven = Enumerable.Range(1, 7).Select(i => A with { Id = Id(i) }).ToArray();
        Assert.Throws<ArgumentOutOfRangeException>(() => RouteSequence.Find(seven, matrix));
        Assert.Throws<ArgumentException>(() => RouteSequence.Find([A, A], matrix));
        Assert.Throws<ArgumentException>(() => RouteSequence.Find([A with { Id = Guid.Empty }, B], matrix));
        Assert.Throws<ArgumentException>(() => RouteSequence.Find([A with { Service = TimeSpan.Zero }, B], matrix));
        Assert.Throws<ArgumentException>(() => RouteSequence.Find([A with { Service = TimeSpan.FromTicks(-1) }, B], matrix));
        Assert.Throws<ArgumentException>(() => RouteSequence.Find([A with { LatestEnd = Eight }, B], matrix));
    }
}
