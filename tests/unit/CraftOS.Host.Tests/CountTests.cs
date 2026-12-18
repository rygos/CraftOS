using CraftOS.Context;
using CraftOS.Inventory;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class CountTests
{
    [Fact]
    public void AllowsAnAbsentDeviceAndFractionalMaterial()
    {
        Assert.Equal(0m, CountRules.Counted("0", "P-0001"));
        Assert.Equal(1m, CountRules.Counted("1.0", "P-0001"));
        Assert.Equal(0.000001m, CountRules.Counted("0.000001", null));
    }

    [Theory]
    [InlineData("-1", null)]
    [InlineData("2", "P-1")]
    [InlineData("0.5", "P-1")]
    [InlineData("1.0000001", null)]
    public void RejectsImpossibleCounts(string input, string? serial) =>
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() => CountRules.Counted(input, serial)).Failure);

    [Fact]
    public void PreservesScannedIdentityWhenRecordingStock()
    {
        Assert.Equal("S-40", CountRules.Identifier(true, "S-40", null));
        Assert.Equal("S-40", CountRules.Identifier(true, null, "s-40"));
        Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() =>
            CountRules.Identifier(true, "S-40", "S-41")).Failure);
        Assert.Throws<ModuleException>(() => CountRules.Identifier(false, null, "A"));
        Assert.Throws<ModuleException>(() => CountRules.Identifier(true, null, null));
    }

    [Theory]
    [InlineData("approve", true, false, Failure.Forbidden)]
    [InlineData("reject", true, false, Failure.Forbidden)]
    [InlineData("approve", false, true, Failure.Conflict)]
    [InlineData("recount", false, false, Failure.Invalid)]
    public void RequiresIndependentCurrentApproval(string decision, bool involved, bool stale, Failure error) =>
        Assert.Equal(error, Assert.Throws<ModuleException>(() => CountRules.CheckReview(decision, involved, stale)).Failure);

    [Fact]
    public void AllowsAnIndependentReviewerToCloseAnObsoleteDifference() =>
        CountRules.CheckReview("reject", false, true);
}
