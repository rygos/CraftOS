using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects;
using CraftOS.Projects.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class ProjectRuleTests
{
    [Theory]
    [InlineData("  AB-{jjjj}-{mm}-{nr} ", 5, 9L, "AB-2027-01-00009")]
    [InlineData("b.{jj}_{NR}", 2, 101L, "B.27_101")]
    [InlineData("{NR}", 12, 999999999999L, "999999999999")]
    public void CompanyNumbersAreStable(string pattern, int digits, long number, string expected)
    {
        var label = OrderNumbers.Validate(pattern, digits, number);
        Assert.Equal(expected, OrderNumbers.Format(label, digits, number, new DateOnly(2027, 1, 23)));
    }

    [Theory]
    [InlineData("{JJ}-{JJJJ}-{NR}", 6, 1L)]
    [InlineData("A-{MM}-{MM}-{NR}", 6, 1L)]
    [InlineData("{NR}A{nr}", 6, 1L)]
    [InlineData("{NR}/Z", 1, 1L)]
    [InlineData("-{NR}", 6, 1L)]
    [InlineData("A-{NR}-{X}", 6, 1L)]
    [InlineData("123456789012345678901{NR}", 6, 1L)]
    [InlineData("A-{NR}", 13, 1L)]
    [InlineData("A-{NR}", 1, 1000000000000L)]
    [InlineData("A-{NR}", 1, 0L)]
    [InlineData("A", 6, 1L)]
    [InlineData(null, 6, 1L)]
    public void InvalidOrAmbiguousNumbersFail(string? pattern, int digits, long first) =>
        Assert.Throws<CustomerException>(() => OrderNumbers.Validate(pattern, digits, first));

    [Theory]
    [InlineData("-0.01", true)]
    [InlineData("10.001", true)]
    [InlineData("2.0010001", false)]
    [InlineData("4,50", true)]
    [InlineData("1e2", false)]
    [InlineData("9999999999999999", false)]
    [InlineData("1.", false)]
    [InlineData(null, false)]
    public void InvalidProjectAmountsFail(string? value, bool money) =>
        Assert.Throws<CustomerException>(() => ProjectAnalysis.Number(value, money));

    [Fact]
    public void ComparisonsNeverConvertUnitsOrAssumeMissingAmounts()
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var actor = Guid.NewGuid();
        var reviewer = Guid.NewGuid();
        var at = DateTime.UnixEpoch;
        ProjectValue Value(int atIndex, string stage, string unit, string quantity) =>
            new(Guid.NewGuid(), ids[atIndex], stage, "material", "Leitung", unit, quantity, "Position", null,
                null, actor, at, reviewer, at, null);
        ProjectValue[] values = [
            Value(0, "plan", "M", "2.5"), Value(0, "actual", "M", "0"),
            Value(1, "plan", "M", "3"), Value(1, "plan", "STK", "1"), Value(1, "actual", "STK", "4")
        ];
        var summary = ProjectAnalysis.Calculate(ids, values, false, false);
        Assert.Equal(2, summary.Totals.Length);
        Assert.Equal("-2.5", Assert.Single(summary.Packages[0].Measures).Difference);
        var length = summary.Totals.Single(t => t.Unit == "M");
        Assert.Equal("5.5", length.Planned);
        Assert.Null(length.Actual);
        Assert.Null(length.Difference);
        Assert.Equal("3", summary.Totals.Single(t => t.Unit == "STK").Difference);
        Assert.Throws<CustomerException>(() => ProjectAnalysis.Calculate([ids[1]], values, true, true));
    }
}
