using CraftOS.Context;
using CraftOS.Scheduling;
using CraftOS.Scheduling.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public class ResourceTests
{
    private static readonly DateTime Now = new(2031, 4, 17, 7, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void PeakCountsConcurrentUnitsOnlyAndTreatsEndAsExclusive()
    {
        Assert.Equal(4, ResourceRules.Peak(Now, Now.AddHours(2), [
            (Now.AddMinutes(-60), Now, 15), (Now.AddMinutes(-15), Now.AddMinutes(45), 2),
            (Now.AddMinutes(45), Now.AddMinutes(90), 3), (Now.AddMinutes(30), Now.AddMinutes(120), 1),
            (Now.AddMinutes(120), Now.AddMinutes(130), 8)]));
        Assert.Equal(0, ResourceRules.Peak(Now, Now.AddHours(1), []));
    }

    [Fact]
    public void FreshnessAndAllWeatherThresholdsMatter()
    {
        var criteria = new WeatherCriteria(true, 30, 8);
        var fresh = new WeatherSample(Guid.NewGuid(), null, Now.AddHours(-6), false, 30, 8);
        Assert.Equal("independent", ResourceRules.Weather(null, null, Now));
        Assert.Equal("suitable", ResourceRules.Weather(criteria, fresh, Now));
        Assert.Equal("unknown", ResourceRules.Weather(criteria, null, Now));
        Assert.Equal("unknown", ResourceRules.Weather(criteria, fresh, Now.AddSeconds(1)));
        Assert.Equal("unknown", ResourceRules.Weather(criteria, fresh, Now.AddHours(-7)));
        Assert.Equal("unsuitable", ResourceRules.Weather(criteria, fresh with { Rain = true }, Now));
        Assert.Equal("unsuitable", ResourceRules.Weather(criteria, fresh with { Temperature = 7 }, Now));
        Assert.Equal("unsuitable", ResourceRules.Weather(criteria, fresh with { Wind = 31 }, Now));
    }

    [Fact]
    public void SlotsFollowLocalWallTimeAcrossMidnight()
    {
        var input = new PreviewWork(null, new(new(2032, 2, 29), "23:00", 30), 2, 90);
        var result = ResourceRules.Candidates(input);
        Assert.Equal(new WorkWindow(new(2032, 3, 1), "00:30", 30), result[1]);
        Assert.Throws<ModuleException>(() => ResourceRules.Candidates(input with { Count = 25 }));
    }

    [Fact]
    public void InvalidOrRepeatedResourceReferencesAreRejected()
    {
        var tool = new ResourceDemand(Guid.NewGuid(), 2);
        var requirements = new WorkResources(null, null, null, [tool, tool]);
        Assert.Throws<ModuleException>(() => ResourceRules.Validate(requirements));
        Assert.Throws<ModuleException>(() => ResourceRules.Validate(requirements with { Items = [tool with { Quantity = 0 }] }));
        Assert.Throws<ModuleException>(() => ResourceRules.Validate(requirements with { Items = [null!] }));
    }
}
