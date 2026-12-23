using System.Globalization;
using CraftOS.Catalog;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class AssemblyNumberSeriesRulesTests
{
    private static readonly Guid Request = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private const long Maximum = AssemblyNumberPattern.Maximum;
    private const long Exhausted = AssemblyNumberPattern.Exhausted;

    [Theory]
    [InlineData("bg/{nr}", 3, 5L, "BG/005")]
    [InlineData("{NR}-SHK", 1, 10L, "10-SHK")]
    [InlineData("7{NR}9", 2, 1L, "7019")]
    [InlineData("A.{NR}_X", 12, 9L, "A.000000000009_X")]
    [InlineData("{NR}", 1, Maximum, "999999999999")]
    public void FormattingUsesCatalogGrammarAndExactRoundTrip(string pattern, int digits, long sequence, string number)
    {
        var format = AssemblyNumberPattern.Parse(pattern, digits);
        Assert.Equal(number, format.Format(sequence));
        Assert.Equal(number, CatalogNumber.Normalize(number));
        Assert.Equal(sequence, format.ExactSequence(number));
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("BG", 1)]
    [InlineData("{NR}{NR}", 1)]
    [InlineData("BG/{NR}/{YEAR}", 1)]
    [InlineData("/{NR}", 1)]
    [InlineData("Ä/{NR}", 1)]
    [InlineData("BG/{NR}\n", 1)]
    [InlineData(" BG/{NR}", 1)]
    [InlineData("BG/{NR}", 0)]
    [InlineData("BG/{NR}", 13)]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ12345678901{NR}", 1)]
    public void RejectsUnsupportedPatternsIncludingWidthAtMaximum(string? pattern, int digits) =>
        Assert.Throws<ModuleException>(() => AssemblyNumberPattern.Parse(pattern, digits));

    [Fact]
    public void ExistingFortyEightCharacterLimitIsNotCrmLimit()
    {
        var format = AssemblyNumberPattern.Parse(new string('A', 36) + "{NR}", 1);
        Assert.Equal(48, format.Format(Maximum).Length);
        Assert.Equal(Maximum, format.ExactSequence(format.Format(Maximum)));
        Assert.Throws<ModuleException>(() => AssemblyNumberPattern.Parse(new string('A', 37) + "{NR}", 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("BG/1")]
    [InlineData("BG/0001")]
    [InlineData("bg/001")]
    [InlineData("BG/000")]
    [InlineData("BG/１２３")]
    [InlineData("BG/+001")]
    [InlineData("BG/001 ")]
    [InlineData("XBG/001")]
    [InlineData("BG/1000000000000")]
    public void DoesNotGuessSequenceFromNonMatchingOldHeads(string? number)
    {
        var format = AssemblyNumberPattern.Parse("BG/{NR}", 3);
        Assert.Null(format.ExactSequence(number));
        Assert.Equal(15L, format.Observe(15, number));
    }

    [Fact]
    public void LegacyManualBehaviorUnchangedAndCannotEnableAutomaticByInput()
    {
        var candidate = AssemblyNumberSeriesRules.Preview(0, AssemblyNumberMode.Manual, null, 1, " bg/12 ", null);
        Assert.Equal(new AssemblyNumberCandidate(0, "BG/12", null, 1), candidate);
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Preview(0, AssemblyNumberMode.Manual, null, 1, null, null));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Preview(0, AssemblyNumberMode.Automatic,
            AssemblyNumberPattern.Parse("BG/{NR}", 1), 1, null, Request));
    }

    [Fact]
    public void ConfigUsesExactHistoricalMaximumAndNeverLowersPriorFloor()
    {
        var first = AssemblyNumberSeriesRules.Configure(0, 0, 1, AssemblyNumberMode.Automatic, "BG/{NR}", 3, 3, 98);
        Assert.Equal(1L, first.Revision);
        Assert.Equal(99L, first.Next);
        var proposed = AssemblyNumberSeriesRules.Preview(first.Revision, first.Mode, first.Pattern, first.Next, null, Request);
        Assert.Equal(new AssemblyNumberCandidate(1, "BG/099", 99, 100), proposed);
        Assert.Equal(proposed, AssemblyNumberSeriesRules.Preview(first.Revision, first.Mode, first.Pattern, first.Next, null, Request));
        // Preview did not mutate the supplied settings or reserve anything.
        Assert.Equal(99L, first.Next);
        var changed = AssemblyNumberSeriesRules.Configure(1, 1, 100, AssemblyNumberMode.Manual, "BG/{NR}/B", 2, null, 22);
        Assert.Equal(2L, changed.Revision);
        Assert.Equal(100L, changed.Next);
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Configure(1, 1, 100,
            AssemblyNumberMode.Manual, "BG/{NR}/B", 2, 99, null));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Configure(0, 1, 100,
            AssemblyNumberMode.Manual, "BG/{NR}/B", 2, null, null));
    }

    [Fact]
    public void ManualNumberUsesSameExistingGrammarAndOnlyExactMatchRaisesFloor()
    {
        var pattern = AssemblyNumberPattern.Parse("BG/{NR}", 3);
        var matching = AssemblyNumberSeriesRules.Preview(3, AssemblyNumberMode.Manual, pattern, 15, "bg/120", null);
        Assert.Equal(new AssemblyNumberCandidate(3, "BG/120", null, 121), matching);
        var unrelated = AssemblyNumberSeriesRules.Preview(3, AssemblyNumberMode.Manual, pattern, 15, "BG/00120", Request);
        Assert.Equal(new AssemblyNumberCandidate(3, "BG/00120", null, 15), unrelated);
        var past = AssemblyNumberSeriesRules.Preview(3, AssemblyNumberMode.Manual, pattern, 15, "BG/010", Request);
        Assert.Equal(15L, past.Next);
    }

    [Fact]
    public void AutomaticRequiresOmittedNumberAndExplicitRequestIdentity()
    {
        var pattern = AssemblyNumberPattern.Parse("BG/{NR}", 1);
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Preview(2, AssemblyNumberMode.Automatic, pattern, 7, "BG/7", Request));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Preview(2, AssemblyNumberMode.Automatic, pattern, 7, "", Request));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Preview(2, AssemblyNumberMode.Automatic, pattern, 7, null, null));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Preview(2, AssemblyNumberMode.Automatic, pattern, 7, null, Guid.Empty));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Preview(2, AssemblyNumberMode.Manual, pattern, 7, "X", Guid.Empty));
    }

    [Fact]
    public void ExhaustionDoesNotWrapAndManualModeCanStillUseOtherFreeNumbers()
    {
        var pattern = AssemblyNumberPattern.Parse("BG/{NR}", 12);
        var last = AssemblyNumberSeriesRules.Preview(1, AssemblyNumberMode.Automatic, pattern, Maximum, null, Request);
        Assert.Equal(new AssemblyNumberCandidate(1, "BG/999999999999", Maximum, Exhausted), last);
        Assert.Throws<ModuleException>(() => pattern.Format(Exhausted));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Preview(1, AssemblyNumberMode.Automatic, pattern, Exhausted, null, Request));
        var manual = AssemblyNumberSeriesRules.Configure(1, 1, Exhausted, AssemblyNumberMode.Manual, "BG/{NR}", 12, null, null);
        Assert.Equal(Exhausted, manual.Next);
        Assert.Equal(new AssemblyNumberCandidate(2, "SPECIAL/A", null, Exhausted),
            AssemblyNumberSeriesRules.Preview(2, manual.Mode, manual.Pattern, manual.Next, "SPECIAL/A", Request));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Configure(2, 2, Exhausted, AssemblyNumberMode.Automatic,
            "OTHER/{NR}", 1, 1, null));
    }

    [Fact]
    public void RejectsInvalidTrustedStateRatherThanInventingNewSeries()
    {
        var pattern = AssemblyNumberPattern.Parse("BG/{NR}", 1);
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Preview(1, AssemblyNumberMode.Manual, null, 1, "X", null));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Preview(0, AssemblyNumberMode.Manual, null, 2, "X", null));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Preview(1, (AssemblyNumberMode)0, pattern, 1, null, Request));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Configure(0, 0, 1, AssemblyNumberMode.Automatic, "BG/{NR}", 1, null, Exhausted));
        Assert.Throws<ModuleException>(() => AssemblyNumberSeriesRules.Configure(long.MaxValue, long.MaxValue, 1,
            AssemblyNumberMode.Manual, "BG/{NR}", 1, null, null));
        Assert.Throws<ModuleException>(() => pattern.Observe(0, "BG/1"));
        Assert.Throws<ModuleException>(() => pattern.Observe(Exhausted + 1, "BG/1"));
    }

    [Fact]
    public void OrdinalIdentitiesRoundTripAcrossAllPaddingWidthsAndDigitSuffixes()
    {
        var source = new[] { 1L, 9L, 10L, 99L, 100L, 999L, 1_000L, Maximum };
        foreach (var width in Enumerable.Range(1, 12))
        foreach (var text in new[] { "{NR}", "BG/{NR}", "X9{NR}22", "{NR}01", "A{NR}_7" })
        {
            var pattern = AssemblyNumberPattern.Parse(text, width);
            foreach (var sequence in source)
            {
                var number = pattern.Format(sequence);
                Assert.Equal(sequence, pattern.ExactSequence(number));
                Assert.Equal(number, CatalogNumber.Normalize(number));
                Assert.Equal(Math.Max(100L, sequence + 1), pattern.Observe(100, number));
            }
        }
        // The format must never depend on ambient numeric culture.
        var current = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            Assert.Equal("BG/007", AssemblyNumberPattern.Parse("BG/{NR}", 3).Format(7));
        }
        finally { CultureInfo.CurrentCulture = current; }
    }
}
