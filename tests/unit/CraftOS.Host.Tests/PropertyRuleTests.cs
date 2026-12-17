using CraftOS.CRM;
using CraftOS.CRM.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PropertyRuleTests
{
    [Theory]
    [InlineData("building", null)]
    [InlineData("floor", "building")]
    [InlineData("room", "floor")]
    public void TheHierarchyHasThreeLevels(string kind, string? parent) =>
        Assert.Equal(kind, PropertyRules.NodeKind(kind, parent));

    [Theory]
    [InlineData("room", "building")]
    [InlineData("floor", null)]
    [InlineData("building", "room")]
    [InlineData("floor", "floor")]
    public void LevelsCannotBeSkippedOrReversed(string kind, string? parent) =>
        Assert.Throws<CustomerException>(() => PropertyRules.NodeKind(kind, parent));

    [Fact]
    public void ANewTermCannotOverlapAnEarlierTerm()
    {
        var start = new DateOnly(2024, 1, 1);
        var end = new DateOnly(2024, 3, 1);
        var prior = new PropertyAssignment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "tenant", Guid.NewGuid(), start, end);
        PropertyRules.CheckChange(prior, Guid.NewGuid(), end);
        Assert.Throws<CustomerException>(() => PropertyRules.CheckChange(prior, Guid.NewGuid(), end.AddDays(-1)));
        Assert.Throws<CustomerException>(() => PropertyRules.CheckChange(prior, null, end.AddDays(1)));
        Assert.Throws<CustomerException>(() => PropertyRules.CheckChange(null, Guid.NewGuid(), DateOnly.MaxValue));
        var active = prior with { Until = null };
        PropertyRules.CheckChange(active, null, end);
        Assert.Throws<CustomerException>(() => PropertyRules.CheckChange(active, Guid.NewGuid(), start));
        Assert.Throws<CustomerException>(() => PropertyRules.CheckChange(active, active.CustomerId, end));
    }
}
