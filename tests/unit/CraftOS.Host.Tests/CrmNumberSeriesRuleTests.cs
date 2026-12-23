using CraftOS.CRM;
using CraftOS.CRM.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class CrmNumberSeriesRuleTests
{
    [Fact]
    public void LiteralPatternAndCounterAreCanonicalExactAndBounded()
    {
        var pattern = CrmNumberPattern.Validate("ku-{nr}-a", 6);
        Assert.Equal("KU-{NR}-A", pattern.Pattern);
        Assert.Equal("KU-000073-A", pattern.Format(73));
        Assert.Equal(73L, pattern.ExactSequence("KU-000073-A"));
        Assert.Equal(CrmNumberPattern.MaxNumber, pattern.ExactSequence(pattern.Format(CrmNumberPattern.MaxNumber)));
        foreach (var value in new[] { "KU-73-A", "KU-0000073-A", "ku-000073-A", "KU-000000-A", "KU-000073-a",
                     "KU-000073-A-OTHER", "OTHER-000073-A", "KU-٠٠٠٠٧٣-A", "KU-9999999999999-A", "KU-+00073-A" })
            Assert.Null(pattern.ExactSequence(value));
    }

    [Theory]
    [InlineData("A-{NR}-{NR}", 6)]
    [InlineData("A-{JJ}-{NR}", 6)]
    [InlineData("A-", 6)]
    [InlineData("A/{NR}", 6)]
    [InlineData("A-{NR} ", 6)]
    [InlineData("Ä-{NR}", 6)]
    [InlineData("-{NR}", 6)]
    [InlineData("ABCDEFGHIJKLMNOPQRSTU{NR}", 6)]
    [InlineData("A-{NR}", 0)]
    [InlineData("A-{NR}", 13)]
    public void InvalidPatternsNeverProduceAnUnallocatableFutureValue(string pattern, int digits) =>
        Assert.Equal(CustomerError.Invalid, Assert.Throws<CustomerException>(() => CrmNumberPattern.Validate(pattern, digits)).Error);

    [Fact]
    public void ImportObservationOnlyAdvancesAndExhaustionCannotRollBack()
    {
        var pattern = CrmNumberPattern.Validate("K-{NR}", 4);
        Assert.Equal(5001, pattern.Observe(10, "K-5000"));
        Assert.Equal(5001, pattern.Observe(5001, "K-0003"));
        Assert.Equal(5001, pattern.Observe(5001, "K-000099"));
        Assert.Equal(5001, pattern.Observe(5001, "OTHER-9999"));
        Assert.Equal(CrmNumberPattern.Exhausted, pattern.Observe(5001, pattern.Format(CrmNumberPattern.MaxNumber)));
        Assert.Equal(CrmNumberPattern.Exhausted, pattern.Observe(CrmNumberPattern.Exhausted, "K-5000"));
        Assert.Equal(CustomerError.Conflict, Assert.Throws<CustomerException>(() => CrmNumberPattern.Forward(5001, 5000)).Error);
        Assert.Equal(CustomerError.Conflict, Assert.Throws<CustomerException>(() => CrmNumberPattern.Forward(CrmNumberPattern.Exhausted, CrmNumberPattern.MaxNumber)).Error);
        Assert.Equal(CustomerError.Invalid, Assert.Throws<CustomerException>(() => pattern.Format(CrmNumberPattern.Exhausted)).Error);
        Assert.Equal(5001, CrmNumberPattern.Forward(5001, 5001));
        Assert.Equal(6000, CrmNumberPattern.Forward(5001, 6000));
    }

    [Fact]
    public void EntirelyNumericAndLiteralDigitBoundariesAreUnambiguous()
    {
        var pattern = CrmNumberPattern.Validate("{NR}", 2);
        Assert.Equal("01", pattern.Format(1));
        Assert.Equal(1L, pattern.ExactSequence("01"));
        Assert.Null(pattern.ExactSequence("1"));
        var literal = CrmNumberPattern.Validate("19{NR}20", 2);
        Assert.Equal(12L, literal.ExactSequence("191220"));
        Assert.Null(literal.ExactSequence("1901220"));
    }
}
