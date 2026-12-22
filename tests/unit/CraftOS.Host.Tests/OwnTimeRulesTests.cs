using System.Text.Json;
using CraftOS.Context;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class OwnTimeRulesTests
{
    private static readonly TimesheetKey Key = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private const string Start = "2026-10-25T02:30:00+02:00";
    private const string Change = "2026-10-25T02:30:00+01:00";
    private const string End = "2026-10-25T02:45:00+01:00";
    private static RecordOwnTime Example() => new(Guid.NewGuid(), Start, End,
    [
        new("Work", Start, Change),
        new("Travel", Change, "2026-10-25T02:30:00.0000001+01:00"),
        new("Break", "2026-10-25T02:35:00+01:00", End)
    ]);

    [Fact]
    public void SummerTimeChangePreservesOneHourAndOneTickAndLeavesTheGapUncounted()
    {
        var sheet = OwnTimeRules.View(OwnTimeRules.Validate(Key, Example()));
        Assert.Equal(new DurationTicks("36000000000", "1", "6000000000"), sheet.TotalsTicks);
        Assert.Equal(Key.Id, sheet.Id);
        Assert.Equal(["Work", "Travel", "Break"], sheet.Intervals.Select(i => i.Kind));
        var json = JsonSerializer.SerializeToElement(sheet, JsonSerializerOptions.Web);
        Assert.Equal("2026-10-25T00:30:00Z", json.GetProperty("start").GetString());
        Assert.Equal("2026-10-25T01:30:00.0000001Z", json.GetProperty("intervals")[1].GetProperty("end").GetString());
        Assert.Equal("1", json.GetProperty("totalsTicks").GetProperty("travel").GetString());
        Assert.False(json.TryGetProperty("employeeId", out _));
    }

    [Theory]
    [InlineData("2027-03-28T01:30:00+01:00", "2027-03-28T03:30:00+02:00", "36000000000")]
    [InlineData("2027-01-04T23:59:59.9999999Z", "2027-01-05T00:00:00Z", "1")]
    public void DurationsUseAbsoluteInstants(string start, string end, string ticks)
    {
        var input = new RecordOwnTime(Guid.NewGuid(), start, end, [new("Travel", start, end)]);
        Assert.Equal(ticks, OwnTimeRules.View(OwnTimeRules.Validate(Key, input)).TotalsTicks.Travel);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2026-10-25T00:30:00")]
    [InlineData("2026-10-25T00:30Z")]
    [InlineData("2026-10-25T00:30:00.12345678Z")]
    [InlineData("2026-10-25T00:30:00.Z")]
    [InlineData("2026-10-25T00:30:00+0000")]
    [InlineData("2026-10-25T00:30:00+15:00")]
    [InlineData("2026-02-30T00:30:00Z")]
    public void MissingOrInexactInstantsAreInvalid(string? value)
    {
        Invalid(Example() with { Start = value });
        Invalid(Example() with { Intervals = [new("Work", value, End)] });
    }

    [Fact]
    public void CompleteInputIsRequiredAndOnlyTheThreeOwnKindsAreAccepted()
    {
        Invalid(Example() with { RequestId = Guid.Empty });
        Invalid(Example() with { Intervals = null });
        Invalid(Example() with { Intervals = [] });
        Invalid(Example() with { Intervals = [null] });
        foreach (var kind in new[] { "Order", "work", "1", "", null })
            Invalid(Example() with { Intervals = [new(kind, Start, End)] });
        Invalid(Example() with { Intervals = [new("Work", Start, End), new("Break", Change, End)] });
        Invalid(Example() with { Intervals = [new("Break", Start, "2026-10-25T01:45:00.0000001Z")] });
        Invalid(Example() with { End = Start });
    }

    private static void Invalid(RecordOwnTime input) =>
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() => OwnTimeRules.Validate(Key, input)).Failure);

    [Fact]
    public void UndeclaredFieldsAreRejectedOnBothLevels()
    {
        var options = JsonSerializerOptions.Web;
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<RecordOwnTime>("""{"employeeId":null}""", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<RecordOwnTime>(
            """{"intervals":[{"membershipId":null}]}""", options));
    }

    [Fact]
    public void RepeatComparesInstantsAndKindInOriginalOrder()
    {
        var input = Example();
        var saved = OwnTimeRules.Validate(Key, input);
        var other = Key with { Id = Guid.NewGuid() };
        var equivalent = input with { Start = "2026-10-25T00:30:00Z", Intervals =
            [new("Work", "2026-10-25T00:30:00Z", "2026-10-25T01:30:00Z"), ..input.Intervals!.Skip(1)] };
        var repeat = OwnTimeRules.Repeat(saved, OwnTimeRules.Validate(other, equivalent));
        Assert.False(repeat.Created);
        Assert.Equal(Key.Id, repeat.Sheet.Id);

        foreach (var changed in new[]
        {
            input with { End = "2026-10-25T01:45:00.0000001Z" },
            input with { Intervals = input.Intervals!.Reverse().ToArray() },
            input with { Intervals = [new("Travel", Start, Change), ..input.Intervals!.Skip(1)] },
            input with { Intervals = [new("Work", Start, "2026-10-25T01:29:59Z"), ..input.Intervals!.Skip(1)] }
        })
            Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() =>
                OwnTimeRules.Repeat(saved, OwnTimeRules.Validate(other, changed))).Failure);
    }

    [Fact]
    public void ACompanyGrantAndSpecificRightsAreRequired()
    {
        static ModuleActor Actor(bool owner, params string[] rights) => new(Key.TenantId, Guid.NewGuid(),
            Guid.NewGuid(), owner, rights.ToHashSet(), [new(Key.CompanyId, "Testbetrieb")]);
        var unrelated = Actor(false, "personnel.staff.read", "scheduling.personal.read");
        Assert.False(OwnTimeRules.Allowed(unrelated, Key.CompanyId, false));
        Assert.False(OwnTimeRules.Allowed(Actor(false, "timetracking.self.write"), Key.CompanyId, true));
        var reader = Actor(false, "timetracking.self.read");
        Assert.True(OwnTimeRules.Allowed(reader, Key.CompanyId, false));
        Assert.False(OwnTimeRules.Allowed(reader, Key.CompanyId, true));
        var writer = Actor(false, "timetracking.self.read", "timetracking.self.write");
        Assert.True(OwnTimeRules.Allowed(writer, Key.CompanyId, true));
        Assert.Equal(Failure.NotFound, Assert.Throws<ModuleException>(() =>
            OwnTimeRules.Allowed(Actor(true), Guid.NewGuid(), true)).Failure);
    }
}
