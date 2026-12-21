using CraftOS.Context;
using CraftOS.Scheduling;
using CraftOS.Scheduling.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public class RequiredJobValidationTests
{
    private static WorkResources Requirements(string? job) => new(null, job, null, []);

    [Theory]
    [InlineData(null)]
    [InlineData("A")]
    [InlineData("Montage und Prüfung")]
    public void AcceptsOmittedOrValidJob(string? job) =>
        ResourceRules.Validate(Requirements(job));

    [Fact]
    public void AcceptsNinetyCharactersAndRejectsTheNext()
    {
        var job = new string('A', 90);
        ResourceRules.Validate(Requirements(job));
        AssertInvalid(job + "B");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Montage\tNord")]
    [InlineData("Montage\nNord")]
    public void RejectsBlankJobsAndEmbeddedControlCharacters(string job) =>
        AssertInvalid(job);

    private static void AssertInvalid(string job)
    {
        var error = Assert.Throws<ModuleException>(() => ResourceRules.Validate(Requirements(job)));
        Assert.Equal(Failure.Invalid, error.Failure);
    }
}
