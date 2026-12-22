using System.Text.Json;
using CraftOS.Context;
using CraftOS.Scheduling;
using CraftOS.Scheduling.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public class RequiredQualificationTests
{
    [Fact]
    public void ExistingDutyJsonRoundTripsWithNoQualification()
    {
        const string json = """{"TeamId":null,"RequiredJob":null,"Weather":null,"Items":[],"DutyType":"standby"}""";
        var needs = JsonSerializer.Deserialize<WorkResources>(json)!;
        ResourceRules.Validate(needs);
        Assert.Null(needs.RequiredQualificationId);
        Assert.Equal(json, JsonSerializer.Serialize(needs));
    }

    [Fact]
    public void QualificationSurvivesWebInputAndStoredAllocationJson()
    {
        var id = Guid.NewGuid();
        var json = $$"""{"items":[],"requiredQualificationId":"{{id}}","dutyType":"emergency"}""";
        var needs = JsonSerializer.Deserialize<WorkResources>(json, JsonSerializerOptions.Web)!;
        ResourceRules.Validate(needs);
        var stored = JsonSerializer.Deserialize<WorkResources>(JsonSerializer.Serialize(needs))!;
        Assert.Equal(id, stored.RequiredQualificationId);
        Assert.Equal("emergency", stored.DutyType);
    }

    [Fact]
    public void RejectsEmptyIdInsteadOfDroppingRequirement() =>
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() =>
            ResourceRules.Validate(new(null, null, null, []) { RequiredQualificationId = Guid.Empty })).Failure);
}
