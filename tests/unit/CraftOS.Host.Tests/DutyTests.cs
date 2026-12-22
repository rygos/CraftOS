using System.Text.Json;
using CraftOS.Context;
using CraftOS.Scheduling;
using CraftOS.Scheduling.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public class DutyTests
{
    private static readonly DateTime Start = new(2031, 4, 19, 2, 0, 0, DateTimeKind.Utc); // 04:00 Berlin
    private static readonly DateTime End = Start.AddHours(4);

    private static ResourceReservation Shift(int from, int to, string? type = "standby") =>
        new(Guid.Empty, "Dienst", Start.AddHours(from), Start.AddHours(to), "A", null, []) { DutyType = type };

    [Fact]
    public void AdjacentShiftsCoverTheWindowEvenWithOverlapOrClipping()
    {
        var gaps = ResourceRules.Uncovered(Start, End, [Shift(2, 6), Shift(-1, 2), Shift(0, 1)]);
        Assert.Empty(gaps.Standby);
        Assert.Equal(new DutyGap(Start, End), Assert.Single(gaps.Emergency));
    }

    [Fact]
    public void OrdinaryWorkAndEmergencyDutyCannotFillStandbyGap()
    {
        var gaps = ResourceRules.Uncovered(Start, End,
            [Shift(0, 2), Shift(3, 4), Shift(2, 3, null), Shift(2, 3, "emergency")]);
        Assert.Equal(new DutyGap(Start.AddHours(2), Start.AddHours(3)), Assert.Single(gaps.Standby));
        Assert.Equal(new[] { new DutyGap(Start, Start.AddHours(2)), new DutyGap(Start.AddHours(3), End) },
            gaps.Emergency);
    }

    [Fact]
    public void PreviousAllocationJsonStillRoundTripsWithoutADutyField()
    {
        const string json = """{"TeamId":null,"RequiredJob":null,"Weather":null,"Items":[]}""";
        var needs = JsonSerializer.Deserialize<WorkResources>(json)!;
        ResourceRules.Validate(needs);
        Assert.Null(needs.DutyType);
        Assert.Equal(json, JsonSerializer.Serialize(needs));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Standby")]
    [InlineData("emergency ")]
    [InlineData("other")]
    public void RejectsUnknownDutyType(string value) =>
        Assert.Throws<ModuleException>(() => ResourceRules.Validate(new(null, null, null, []) { DutyType = value }));
}
