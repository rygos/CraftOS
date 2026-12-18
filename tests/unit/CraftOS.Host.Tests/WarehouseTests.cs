using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Xunit;
using static CraftOS.Inventory.WarehouseRules;

namespace CraftOS.Host.Tests;

public sealed class WarehouseTests
{
    [Theory]
    [InlineData("main", null)]
    [InlineData("outside", null)]
    [InlineData("vehicle", "KI-V 101")]
    [InlineData("site", "Auftrag 104")]
    public void PhysicalAssignmentFollowsSiteType(string kind, string? value) =>
        Assert.Equal(value, Assignment(kind, value));

    [Theory]
    [InlineData("main", "Fahrzeug")]
    [InlineData("site", " ")]
    [InlineData("vehicle", null)]
    [InlineData("other", null)]
    public void InvalidAssignmentsAreRejected(string kind, string? value) =>
        Assert.Throws<ModuleException>(() => Assignment(kind, value));

    [Theory]
    [InlineData("consign", 8)]
    [InlineData("take", 8)]
    [InlineData("return", -8)]
    public void SupplierStockRequiresPlaceAndOwner(string kind, int delta)
    {
        var entry = new PostStockEntry(Guid.NewGuid(), 0, kind, "8", "Übernahme", Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(delta, QuantityChange(entry));
        Assert.Throws<ModuleException>(() => QuantityChange(entry with { PlaceId = null }));
        Assert.Throws<ModuleException>(() => QuantityChange(entry with { SupplierId = null }));
        Assert.Throws<ModuleException>(() => QuantityChange(entry with { Kind = "in" }));
    }

    [Fact]
    public void PhysicalAndOwnedLimitsAreIndependent()
    {
        CheckPosition("take", 3, 0, 3, 5, 6);
        CheckPosition("return", -3, 0, 3, 0, 0);
        Assert.Throws<ModuleException>(() => CheckPosition("take", 3.000001m, 4, 3, 4, 4));
        Assert.Throws<ModuleException>(() => CheckPosition("take", 1, 0, 1, 0, 999999999m));
        Assert.Throws<ModuleException>(() => CheckPosition("out", -2, 1, 8, 7, 7));
        Assert.Throws<ModuleException>(() => CheckPosition("out", -2, 7, 8, 1, 7));
        Assert.Throws<ModuleException>(() => CheckPosition("return", -1, 9, 0, 9, 9));
    }

    [Fact]
    public void SafetyInstructionsKeepTheirLineBreaksAndRejectControlCharacters()
    {
        var test = new DescribeHazard(0, "Test", "Probe", "Blatt A", "Erstens\r\nZweitens", "Prüfung");
        Assert.Equal("Erstens\nZweitens", SafetyDetails(test).Information);
        Assert.Throws<ModuleException>(() => SafetyDetails(test with { Information = "Text\0Fehler" }));
        Assert.Throws<ModuleException>(() => SafetyDetails(test with { Information = new string('A', 1201) }));
        Assert.Throws<ModuleException>(() => SafetyDetails(test with { Information = "\n " }));
    }

    [Fact]
    public void OnlyTheCurrentCompleteInformationCanBeReleased()
    {
        var sheet = new HazardInfo(3, "T", "Test", "Blatt A", "Testinhalt", false,
            "Testfassung", Guid.NewGuid(), DateTime.UnixEpoch);
        var decision = new DecideSafety(3, true, "Prüfung");
        CheckRelease(sheet, decision);
        Assert.Throws<ModuleException>(() => CheckRelease(sheet with { Reference = null }, decision));
        Assert.Throws<ModuleException>(() => CheckRelease(sheet with { Information = null }, decision));
        Assert.Throws<ModuleException>(() => CheckRelease(sheet, decision with { Revision = 2 }));
        Assert.Throws<ModuleException>(() => CheckRelease(sheet, decision with { Approve = null }));
    }
}
