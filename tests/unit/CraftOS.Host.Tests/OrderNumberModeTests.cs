using System.Text.RegularExpressions;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects;
using CraftOS.Projects.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class OrderNumberModeTests
{
    [Theory]
    [InlineData("A.{JJJJ}-{MM}-{NR}", 3, "A.2009-12-081", "081")]
    [InlineData("A.{JJJJ}-{MM}-{NR}", 3, "A.0001-01-1234", "1234")]
    [InlineData("A.{JJJJ}-{MM}-{NR}", 3, "A.0000-01-1234", null)]
    [InlineData("A.{JJJJ}-{MM}-{NR}", 3, "AX2022-01-1234", null)]
    [InlineData("A.{JJJJ}-{MM}-{NR}", 3, "A.2022-00-423", null)]
    [InlineData("A.{JJJJ}-{MM}-{NR}", 3, "A.2022-13-423", null)]
    [InlineData("A.{JJJJ}-{MM}-{NR}", 3, "A.2022-01-0042", null)]
    [InlineData("A.{JJJJ}-{MM}-{NR}", 3, "A.2022-01-42", null)]
    [InlineData("A.{JJJJ}-{MM}-{NR}", 3, "A.2022-01-042x", null)]
    [InlineData("{NR}{JJ}{MM}", 2, "480012", "48")]
    [InlineData("{NR}{JJ}{MM}", 2, "19990012", "1999")]
    [InlineData("A-{NR}", 12, "A-999999999999", "999999999999")]
    [InlineData("A-{NR}", 12, "A-1000000000000", null)]
    [InlineData("A-{NR}", 1, "A-09", null)]
    [InlineData("A-{NR}", 1, "A-10", "10")]
    public void MatchesOnlyCanonicalHistoricalNumbers(string pattern, int digits, string number, string? expected)
    {
        var match = Regex.Match(number, OrderNumbers.Expression(pattern, digits), RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));
        Assert.Equal(expected, match.Success ? match.Groups[1].Value : null);
    }

    [Fact]
    public void UtcRolloverChangesOnlyTheDatePortion()
    {
        const string pattern = "BW-{JJJJ}.{MM}-{NR}";
        var last = new DateOnly(2026, 12, 31);
        var next = last.AddDays(1);
        var issued = OrderNumbers.Format(pattern, 4, 9999, last);
        Assert.Equal("BW-2026.12-9999", issued);
        Assert.Equal("BW-2027.01-10000", OrderNumbers.Format(pattern, 4, 10000, next));
        Assert.Matches(OrderNumbers.Expression(pattern, 4), issued);
        Assert.DoesNotMatch(OrderNumbers.Expression(pattern, 4, next), issued);
    }

    [Fact]
    public void LegacyIsNotAnExplicitSettingAndManualExhaustionIsNeverAnAutomaticSeed()
    {
        var input = new SetOrderSeries(3, " n-{nr} ", 5, OrderNumbers.MaxNumber + 1, " Ende ", "manual");
        var draft = SeriesDraft.Read(input, 3);
        Assert.Equal("N-{NR}", draft.Pattern);
        Assert.Equal("Ende", draft.Reason);
        Assert.Equal(CustomerError.Conflict, Assert.Throws<CustomerException>(() => SeriesDraft.Read(input, 4)).Error);
        foreach (var mode in new[] { "automatic", "legacy", "standard", "", null })
            Assert.Throws<CustomerException>(() => SeriesDraft.Read(input with { Mode = mode }, 3));
        Assert.Throws<CustomerException>(() => SeriesDraft.Read(input with { Mode = "legacy", First = 1 }, 3, true));
    }
}
