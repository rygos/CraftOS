using CraftOS.Context;
using CraftOS.Scheduling;
using CraftOS.Scheduling.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public class RoutePreviewTests
{
    private static readonly RouteWindow A = new("A", "08:00", "08:30", 15);
    private static readonly RouteWindow B = new("B", "08:30", "09:45", 15);
    private static readonly ManualLeg AB = new("A", "B", 30);
    private static readonly ManualLeg BA = new("B", "A", 25);
    private static readonly ManualRoute Pair = new(new(2031, 4, 17), [A, B], [AB, BA]);

    private static void Invalid(ManualRoute? input) =>
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() => RoutePreview.Calculate(input)).Failure);

    [Theory]
    [InlineData("09:45", "ACB", 15, 10)]
    [InlineData("09:00", "ABC", 50, 0)]
    public void UsesDirectedMinutesAndLatestFinish(string deadline, string order, int travel, int wait)
    {
        var result = RoutePreview.Calculate(Pair with
        {
            Stops = [B with { Stop = "C" }, B with { LatestEnd = deadline }, A],
            Legs = [AB, BA, new("A", "C", 5), new("C", "A", 25), new("C", "B", 10), new("B", "C", 20)]
        });
        Assert.Equal("manual", result.Source);
        var plan = Assert.IsType<PreviewItinerary>(result.Plan);
        Assert.Equal(order, string.Concat(plan.Visits.Select(v => v.Stop)));
        Assert.Equal(travel, plan.TravelMinutes);
        Assert.Equal(wait, plan.WaitMinutes);
        Assert.Equal(wait, plan.Visits[1].WaitMinutes);
        Assert.Equal(0, plan.Visits[0].TravelMinutes);
        Assert.Equal(new DateTimeOffset(2031, 4, 17, 6, 0, 0, TimeSpan.Zero), plan.Visits[0].StartUtc);
    }

    [Fact]
    public void RejectsIncompleteDuplicateAndInvalidLegs()
    {
        Invalid(Pair with { Legs = null });
        Invalid(Pair with { Legs = [AB] });
        Invalid(Pair with { Legs = [AB, BA, AB] });
        foreach (var bad in new ManualLeg[] { AB, new("A", "A", 1), new("B", "C", 25),
                     new("B", "A", null), new("B", "A", -1), new("B", "A", 1, true), null! })
            Invalid(Pair with { Legs = [AB, bad] });
    }

    [Fact]
    public void ExplicitZeroCanBeUsedButUnreachableDoesNotProduceAPartialPlan()
    {
        var blocked = new ManualLeg("A", "B", null, true);
        var none = RoutePreview.Calculate(Pair with { Legs = [blocked, BA] });
        Assert.Equal("manual", none.Source);
        Assert.Null(none.Plan);
        var zero = RoutePreview.Calculate(Pair with { Legs = [new("A", "B", 0), BA] });
        Assert.Equal(0, zero.Plan!.TravelMinutes);
        Assert.Equal(15, zero.Plan.WaitMinutes);
    }

    [Fact]
    public void RequiresTwoToSixDistinctLocalStopsAndPositiveWindows()
    {
        Invalid(null);
        Invalid(Pair with { Stops = [A], Legs = [] });
        Invalid(Pair with { Stops = [A, B, A, B, A, B, A], Legs = new ManualLeg[42] });
        foreach (var bad in new RouteWindow[] { A, B with { Stop = "G" }, B with { Stop = "BB" },
                     B with { ServiceMinutes = 0 }, B with { LatestEnd = "08:30" }, null! })
            Invalid(Pair with { Stops = [A, bad] });
    }

    [Fact]
    public void CountsElapsedMinutesAcrossTheSpringChange()
    {
        var input = Pair with
        {
            Day = new(2031, 3, 30),
            Stops = [new("A", "01:45", "03:15", 30), new("B", "03:40", "04:00", 20)],
            Legs = [new("A", "B", 10), BA]
        };
        var plan = Assert.IsType<PreviewItinerary>(RoutePreview.Calculate(input).Plan);
        Assert.Equal(15, plan.WaitMinutes);
        Assert.Equal(new DateTimeOffset(2031, 3, 30, 1, 15, 0, TimeSpan.Zero), plan.Visits[0].EndUtc);
    }

    [Theory]
    [InlineData(3, 30)]
    [InlineData(10, 26)]
    public void RejectsMissingOrAmbiguousBerlinBoundaries(int month, int day)
    {
        var input = Pair with { Day = new(2031, month, day) };
        Invalid(input with { Stops = [A with { EarliestStart = "02:15" }, B] });
        Invalid(input with { Stops = [new("A", "01:00", "02:30", 15), B] });
    }
}
