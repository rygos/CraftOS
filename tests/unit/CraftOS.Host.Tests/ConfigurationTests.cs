using CraftOS.Automation;
using CraftOS.Licensing;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class ConfigurationTests
{
    [Theory]
    [InlineData("  ab ", "AB")]
    [InlineData("LAGER-2", "LAGER-2")]
    [InlineData("1", null)]
    [InlineData("A B", null)]
    [InlineData("A\n", null)]
    [InlineData("Ü", null)]
    [InlineData("ABCDEFGHIJKLMNOPQ", null)]
    public void NormalizesOnlyUnambiguousPrefixes(string raw, string? value) =>
        Assert.Equal(value, NumberRules.Prefix(raw));

    [Fact]
    public void ACounterNeverWraps()
    {
        Assert.Equal("N-000001", NumberRules.Format("N", 1));
        Assert.Equal("N-999999999", NumberRules.Format("N", 999999999));
        Assert.Null(NumberRules.Format("N", 0));
        Assert.Null(NumberRules.Format("N", 1000000000));
    }

    [Theory]
    [InlineData("NW", 41, ".", 5, "NW.00041")]
    [InlineData("NW-1", 2, "-", 1, "NW-1-2")]
    [InlineData("NW", 100000, "-", 5, "NW-100000")]
    [InlineData("NW", 999999999, ".", 1, "NW.999999999")]
    [InlineData("NW", 42, "", 5, null)]
    [InlineData("NW", 42, "/", 5, null)]
    [InlineData("NW", 42, "-", 0, null)]
    [InlineData("NW", 42, "-", 10, null)]
    public void OnlyDelimitedCountersWithBoundedMinimumWidth(string prefix, long sequence,
        string separator, int digits, string? expected) =>
        Assert.Equal(expected, NumberRules.Format(prefix, sequence, separator, digits));

    [Fact]
    public void ExplicitAssignmentsStayWithinOneTenantCompanyAndModule()
    {
        var tenant = Guid.NewGuid();
        var company = Guid.NewGuid();
        var assignment = $"{tenant}/{company}/M28";
        var entitlement = new ModuleEntitlements(assignment, true);
        Assert.True(entitlement.Licensed(tenant, company, "M28"));
        Assert.False(entitlement.Licensed(tenant, company, "M36"));
        Assert.False(entitlement.Licensed(Guid.NewGuid(), company, "M28"));
        Assert.False(entitlement.Licensed(tenant, Guid.NewGuid(), "M28"));
        Assert.False(new ModuleEntitlements(null, false).Licensed(tenant, company, "M36"));
        Assert.Throws<FormatException>(() => new ModuleEntitlements(assignment + ";" + assignment, false));
        Assert.Throws<FormatException>(() => new ModuleEntitlements($"{tenant}/{company}/M00", true));
    }
}
