using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class OrderNumberContinuationTests
{
    [Theory]
    [InlineData("  AB-{jjjj}-{mm}-{nr} ", 5, "AB-2027-01-00009", 9L)]
    [InlineData("B.{JJ}_{NR}", 2, "B.27_101", 101L)]
    [InlineData("{NR}{JJJJ}{MM}", 1, "123202712", 123L)]
    [InlineData("{MM}{NR}{JJ}", 2, "010900", 9L)]
    [InlineData("{NR}{JJJJ}", 1, "10001", 1L)]
    [InlineData("{NR}", 12, "999999999999", 999999999999L)]
    public void CanonicalNumbersRoundTrip(string pattern, int digits, string number, long expected)
        => Assert.Equal(expected, new OrderNumberContinuation(pattern, digits).Match(number));

    [Theory]
    [InlineData("AB-2027-01-0009")]
    [InlineData("AB-2027-01-000009")]
    [InlineData("AB-2027-00-00009")]
    [InlineData("AB-2027-13-00009")]
    [InlineData("AB-0000-01-00009")]
    [InlineData("AB-2027-01-00000")]
    [InlineData("ab-2027-01-00009")]
    [InlineData("AB-2027-01-+0009")]
    [InlineData("AB-2027-01-００００９")]
    [InlineData(" AB-2027-01-00009")]
    [InlineData("AB-2027-01-1000000000000")]
    [InlineData("AB-2027-01-00009X")]
    [InlineData(null)]
    public void NoncanonicalNumbersNeverAdvance(string? number)
        => Assert.Null(new OrderNumberContinuation("AB-{JJJJ}-{MM}-{NR}", 5).Match(number));

    [Fact]
    public void AllSupportedTokenPositionsAndWidthsRoundTrip()
    {
        string[] patterns = ["{NR}", "{JJ}{NR}{MM}", "{NR}{MM}{JJ}", "{MM}{JJ}{NR}",
            "{JJJJ}{MM}{NR}", "{NR}{JJJJ}{MM}", "{MM}{NR}{JJJJ}", "AB.{NR}-{MM}_{JJJJ}"];
        DateOnly[] days = [new(1, 1, 1), new(1999, 12, 31), new(2000, 1, 1), new(9999, 12, 31)];
        long[] numbers = [1, 9, 10, 999, 1000, OrderNumbers.MaxNumber];
        foreach (var pattern in patterns)
        foreach (var digits in Enumerable.Range(1, 12))
        foreach (var day in days)
        foreach (var sequence in numbers)
        {
            var matcher = new OrderNumberContinuation(pattern, digits);
            var formatted = OrderNumbers.Format(pattern, digits, sequence, day);
            Assert.Equal(sequence, matcher.Match(formatted));
        }
    }

    [Fact]
    public void ProposedAndPriorPatternFoldKeepOneGlobalFloor()
    {
        var old = new OrderNumberContinuation("AU-{JJJJ}-{NR}", 4);
        var proposed = new OrderNumberContinuation("X-{MM}-{NR}", 3);
        var floor = OrderNumberContinuation.InitialFloor(120, 99, 110);
        foreach (var number in new[] { "AU-2020-0400", "X-12-500", "X-01-300", "AU-2028-0100", "X-00-999" })
            floor = proposed.Observe(old.Observe(floor, number), number);
        Assert.Equal(501, floor);
        Assert.Equal(501, proposed.Observe(floor, "X-12-500"));
        Assert.Equal(501, OrderNumberContinuation.InitialFloor(floor, 20, 30));
    }

    [Fact]
    public void ExhaustionNeverWrapsOrResets()
    {
        var matcher = new OrderNumberContinuation("AU-{NR}", 1);
        var exhausted = OrderNumberContinuation.Exhausted;
        Assert.Equal(exhausted, matcher.Observe(1, "AU-999999999999"));
        Assert.Equal(exhausted, matcher.Observe(exhausted, "AU-1"));
        Assert.Equal(exhausted, OrderNumberContinuation.InitialFloor(1, OrderNumbers.MaxNumber, 0));
        Assert.Equal(exhausted, OrderNumberContinuation.InitialFloor(exhausted, 0, 0));
        Assert.Throws<CustomerException>(() => matcher.Observe(exhausted + 1, "AU-1"));
        Assert.Throws<CustomerException>(() => OrderNumberContinuation.InitialFloor(1, -1, 0));
        Assert.Throws<CustomerException>(() => OrderNumberContinuation.InitialFloor(0, 0, 0));
    }

    [Theory]
    [InlineData("{JJ}-{JJJJ}-{NR}", 1)]
    [InlineData("{NR}-{NR}", 1)]
    [InlineData("{MM}-{MM}-{NR}", 1)]
    [InlineData("{NR}-{X}", 1)]
    [InlineData("{NR}", 13)]
    public void ExistingValidationRemainsAuthority(string pattern, int digits)
        => Assert.Throws<CustomerException>(() => new OrderNumberContinuation(pattern, digits));
}
