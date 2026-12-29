using CraftOS.Quality.Fixtures;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class QualityCaseV1Tests(ITestOutputHelper output)
{
    [Fact]
    public void AllSyntheticQualityCaseScenariosPass() =>
        Assert.Equal(0, QualityCaseV1Fixture.RunAll(output.WriteLine));
}
