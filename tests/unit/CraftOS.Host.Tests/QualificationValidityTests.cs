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
