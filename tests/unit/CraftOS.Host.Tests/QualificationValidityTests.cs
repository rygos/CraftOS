using CraftOS.HumanResources;
using Xunit;

namespace CraftOS.Host.Tests;

public class QualificationValidityTests
{
    private static readonly Guid Required = new("10000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = new("10000000-0000-4000-8000-000000000002");
    private static readonly DateTimeOffset At = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);
    private static readonly QualificationWindow Current = new(Required, At.AddDays(-1), At.AddDays(1));

    [Fact]
    public void AdjacentAndOverlappingWindowsCoverTheWholeAssignmentInAnyOrder()
    {
        var end = At.AddHours(2);
        QualificationWindow[] windows =
        [
            new(Required, At.AddHours(1), end),
            new(Required, At.AddMinutes(5), At.AddMinutes(15)),
            new(Required, At, At.AddMinutes(45)),
            new(Required, At.AddMinutes(30), At.AddHours(1))
        ];
        Assert.True(QualificationValidity.Covers(Required, At, end, windows));
        Assert.True(QualificationValidity.Covers(Required, At, end, windows.Reverse()));
        Assert.False(QualificationValidity.Covers(Required, At.AddTicks(-1), end, windows));
        Assert.False(QualificationValidity.Covers(Required, At, end.AddTicks(1), windows));
    }

    [Fact]
    public void AnotherQualificationCannotBridgeEvenATick()
    {
        var split = At.AddMinutes(30);
        Assert.False(QualificationValidity.Covers(Required, At, At.AddHours(1),
        [
            new(Required, At, split),
            new(Other, At, At.AddHours(1)),
            new(Required, split.AddTicks(1), At.AddHours(1))
        ]));
    }

    [Fact]
    public void FullDurationUsesAbsoluteTimeAcrossTheRepeatedHour()
    {
        var start = new DateTimeOffset(2027, 10, 31, 2, 30, 0, TimeSpan.FromHours(2));
        var end = new DateTimeOffset(2027, 10, 31, 2, 30, 0, TimeSpan.FromHours(1));
        Assert.True(QualificationValidity.Covers(Required, start, end,
            [new(Required, start.ToUniversalTime(), end.ToUniversalTime())]));
        Assert.False(QualificationValidity.Covers(Required, start, end,
            [new(Required, start, start.AddMinutes(59))]));
    }

    [Fact]
    public void MissingAssignmentsAndInvalidInputsCannotCoverAWindow()
    {
        Assert.False(QualificationValidity.Covers(Required, At, At.AddHours(1), []));
        Assert.False(QualificationValidity.Covers(Guid.Empty, At, At.AddHours(1),
            [Current with { QualificationId = Guid.Empty }]));
        Assert.False(QualificationValidity.Covers(Required, At, At, [Current]));
        Assert.False(QualificationValidity.Covers(Required, At, At.AddTicks(-1), [Current]));
    }

    [Fact]
    public void NoRequirementAllowsAnEmptySelection() =>
        Assert.True(QualificationValidity.MeetsRequirement(null, At, []));

    [Fact]
    public void MissingQualificationDoesNotMeetRequirement() =>
        Assert.False(QualificationValidity.MeetsRequirement(Required, At, []));

    [Fact]
    public void EmptyIdentifierCannotMatchOrRemoveARequirement() =>
        Assert.False(QualificationValidity.MeetsRequirement(Guid.Empty, At,
            [Current with { QualificationId = Guid.Empty }]));

    [Fact]
    public void OtherQualificationAndPastAndFutureMatchesCannotCombine()
    {
        Assert.False(QualificationValidity.MeetsRequirement(Required, At,
        [
            Current with { QualificationId = Other },
            Current with { ValidUntilExclusive = At.AddTicks(-1) },
            Current with { ValidFrom = At.AddTicks(1) }
        ]));
    }

    [Fact]
    public void OneCurrentMatchSufficesRegardlessOfOrder()
    {
        QualificationWindow[] windows =
        [
            Current,
            Current with { QualificationId = Other },
            Current with { ValidFrom = At.AddDays(1), ValidUntilExclusive = At.AddDays(2) }
        ];

        Assert.True(QualificationValidity.MeetsRequirement(Required, At, windows));
        Assert.True(QualificationValidity.MeetsRequirement(Required, At, windows.Reverse()));
    }

    [Fact]
    public void IncludesStartAndExcludesEndAcrossOffsets()
    {
        var start = new DateTimeOffset(2027, 10, 31, 2, 30, 0, TimeSpan.FromHours(2));
        var end = new DateTimeOffset(2027, 10, 31, 2, 30, 0, TimeSpan.FromHours(1));
        QualificationWindow[] windows = [new(Required, start, end)];

        Assert.True(QualificationValidity.MeetsRequirement(Required, start.ToUniversalTime(), windows));
        Assert.True(QualificationValidity.MeetsRequirement(Required, end.ToUniversalTime().AddTicks(-1), windows));
        Assert.False(QualificationValidity.MeetsRequirement(Required, end.ToUniversalTime(), windows));
    }
}
