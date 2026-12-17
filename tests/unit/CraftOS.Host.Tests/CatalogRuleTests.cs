using CraftOS.Catalog;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class CatalogRuleTests
{
    [Theory]
    [InlineData("  a-b.c/0_3 ", "A-B.C/0_3")]
    [InlineData("00001", "00001")]
    public void KeysPreserveLeadingZeroes(string value, string expected) =>
        Assert.Equal(expected, CatalogRules.Number(value));

    [Theory]
    [InlineData(null)]
    [InlineData(" Δ ")]
    [InlineData("-X")]
    [InlineData("a b")]
    [InlineData("x\r")]
    [InlineData("1234567890123456789012345678901234567890123456789")]
    public void InvalidNumbersFail(string? input) => Assert.Throws<ModuleException>(() => CatalogRules.Number(input));

    [Theory]
    [InlineData("text", " DN 32 ", "DN 32")]
    [InlineData("decimal", "003.400", "3.4")]
    [InlineData("decimal", "-0.0120", "-0.012")]
    [InlineData("boolean", "false", "false")]
    public void FeaturesUseGroupType(string type, string input, string expected) =>
        Assert.Equal(expected, CatalogRules.FeatureValue(type, input));

    [Theory]
    [InlineData("text", "   ")]
    [InlineData("boolean", "1")]
    [InlineData("decimal", "12,50")]
    [InlineData("decimal", "1e2")]
    [InlineData("decimal", "2.")]
    [InlineData("number", "1")]
    public void InvalidAttributesNeverBecomeText(string type, string value) =>
        Assert.Throws<ModuleException>(() => CatalogRules.FeatureValue(type, value));

    [Fact]
    public void ScannerDoesNotNormalizeIdentity()
    {
        Assert.Equal("v1:Ab-01", CatalogRules.Payload("v1:Ab-01", 8));
        foreach (var invalid in new[] { "v1:Ab-01 ", " ab", "\t0", "QR\n2", "123456789" })
            Assert.Throws<ModuleException>(() => CatalogRules.Payload(invalid, 8));
    }

    [Fact]
    public void OneNumberPerSupplier()
    {
        var input = new SupplyCode("ma-1", "x/y");
        Assert.Equal(new SupplyCode("MA-1", "X/Y"), CatalogRules.Suppliers([input]).Single());
        Assert.Throws<ModuleException>(() => CatalogRules.Suppliers([input, new SupplyCode("MA-1", "Y")]));
        Assert.Throws<ModuleException>(() => CatalogRules.Suppliers([null!]));
    }

    [Fact]
    public void ApprovalsRequireTwoDifferentVariants()
    {
        var id = Guid.NewGuid();
        CatalogRules.ValidateLink(id, Guid.NewGuid(), "replacement");
        CatalogRules.ValidateLink(id, Guid.NewGuid(), "alternative");
        Assert.Throws<ModuleException>(() => CatalogRules.ValidateLink(id, id, "replacement"));
        Assert.Throws<ModuleException>(() => CatalogRules.ValidateLink(id, Guid.NewGuid(), "any"));
    }
}
