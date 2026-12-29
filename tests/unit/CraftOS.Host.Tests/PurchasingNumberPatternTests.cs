using CraftOS.Context;
using CraftOS.Purchasing;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PurchasingNumberPatternTests
{
    private static readonly DateOnly Day = new(2028, 2, 29);
    private const long Maximum = 999_999_999_999;

    private static void Invalid(Action action) =>
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(action).Failure);

    [Fact]
    public void OrderReferenceIsExactAndHasItsOwnAlphabetAndLimit()
    {
        var value = "0.a-Z_" + new string('9', 26);
        Assert.Equal(value, PurchaseOrderNumber.Parse(value).Value);
        Invalid(() => PurchaseOrderNumber.Parse(value + "0"));
        Invalid(() => PurchaseOrderNumber.Parse("S/1"));
        Invalid(() => PurchaseOrderNumber.Parse(" NA "));
        Invalid(() => PurchaseOrderNumber.Parse("NA"));
        Invalid(() => PurchaseOrderNumber.Parse("na"));
        Assert.Equal("NA", SupplierMasterNumber.Parse("na").Value);
        Assert.Equal("S/1", SupplierMasterNumber.Parse("s/1").Value);
    }

    [Fact]
    public void SupplierUsesExistingRawLimitBeforeTrimmingAndCanonicalizing()
    {
        var raw = "\u00a0a/b._-" + new string('7', 40) + "\u2029";
        Assert.Equal(48, raw.Length);
        Assert.Equal("A/B._-" + new string('7', 40), SupplierMasterNumber.Parse(raw).Value);
        Invalid(() => SupplierMasterNumber.Parse(raw + " "));
        Invalid(() => PurchaseOrderNumber.Parse("\u00a0B1"));
        Invalid(() => PurchaseOrderNumber.Parse("B1 "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("_A")]
    [InlineData("Ä1")]
    [InlineData("A١")]
    [InlineData("A B")]
    [InlineData("A\u00a0B")]
    [InlineData("\tA")]
    [InlineData("A\r\n")]
    [InlineData("A\0")]
    [InlineData("A\ufeff")]
    public void NeitherTypeAcceptsInvalidRawValues(string? value)
    {
        Invalid(() => PurchaseOrderNumber.Parse(value));
        Invalid(() => SupplierMasterNumber.Parse(value));
    }

    [Fact]
    public void ExplicitOrderDateOnlySubstitutesTheYearAndNeverChangesTheSequence()
    {
        const string pattern = "b-{jjjj}-{nr}";
        var december = new DateOnly(2027, 12, 31);
        var january = new DateOnly(2028, 1, 1);
        var order = PurchaseOrderNumber.Format(pattern, 4, 12345, december);
        Assert.Equal("B-2027-12345", order.Value);
        Assert.Equal(12345L, order.ExactSequence(pattern, 4, december));
        Assert.Null(order.ExactSequence(pattern, 4, january));
        Assert.Equal("B-2028-12345", PurchaseOrderNumber.Format(pattern, 4, 12345, january).Value);
        Assert.Equal(order, PurchaseOrderNumber.Format(pattern, 4, 12345, december));
        Invalid(() => PurchaseOrderNumber.Format(pattern, 4, 1, default));
        Invalid(() => PurchaseOrderNumber.Format("{JJJJ}{NR}{JJJJ}", 4, 1, Day));
        Invalid(() => SupplierMasterNumber.Format(pattern, 4, 1));
    }

    [Fact]
    public void WidestPossibleRenderingMustFitEvenForAOneDigitExample()
    {
        var order = new string('B', 16) + "{JJJJ}{NR}";
        var supplier = new string('S', 35) + "/{NR}";
        var a = PurchaseOrderNumber.Format(order, 1, Maximum, Day);
        var b = SupplierMasterNumber.Format(supplier, 12, Maximum);
        Assert.Equal(32, a.Value.Length);
        Assert.Equal(48, b.Value.Length);
        Assert.Equal(Maximum, a.ExactSequence(order, 1, Day));
        Assert.Equal(Maximum, b.ExactSequence(supplier, 12));
        Invalid(() => PurchaseOrderNumber.Format(order + "X", 1, 1, Day));
        Invalid(() => SupplierMasterNumber.Format(supplier + "X", 1, 1));
        Invalid(() => PurchaseOrderNumber.Format("B/{NR}", 1, 1, Day));
    }

    [Fact]
    public void OnlyTheExactRenderingOfTheTypedValueMatches()
    {
        const string pattern = "12{NR}34";
        var order = PurchaseOrderNumber.Format(pattern, 3, 7, Day);
        var supplier = SupplierMasterNumber.Format(pattern, 3, 7);
        Assert.Equal("1200734", order.Value);
        Assert.Equal(order.Value, supplier.Value);
        Assert.Equal(7L, order.ExactSequence(pattern, 3, Day));
        Assert.Equal(7L, supplier.ExactSequence(pattern, 3));
        foreach (var value in new[] { "12734", "12000734", "1200034", "1200A34", "1300734", "1200735",
                     "1234", "12100000000000034" })
        {
            Assert.Null(PurchaseOrderNumber.Parse(value).ExactSequence(pattern, 3, Day));
            Assert.Null(SupplierMasterNumber.Parse(value).ExactSequence(pattern, 3));
        }
        Assert.Null(PurchaseOrderNumber.Parse("b-007").ExactSequence("B-{NR}", 3, Day));
        Assert.Equal(7L, SupplierMasterNumber.Parse(" s/007 ").ExactSequence("S/{NR}", 3));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("B-")]
    [InlineData("{NR}{nr}")]
    [InlineData("B-{NR}-{X}")]
    [InlineData("-{NR}")]
    [InlineData("Ä-{NR}")]
    [InlineData("{NR}\n")]
    [InlineData(" {NR}")]
    [InlineData("A {NR}")]
    public void InvalidTemplatesCannotProduceAnExample(string? pattern)
    {
        Invalid(() => PurchaseOrderNumber.Format(pattern, 2, 1, Day));
        Invalid(() => SupplierMasterNumber.Format(pattern, 2, 1));
    }

    [Theory]
    [InlineData(0, 1L)]
    [InlineData(13, 1L)]
    [InlineData(1, 0L)]
    [InlineData(1, -1L)]
    [InlineData(1, Maximum + 1)]
    [InlineData(1, long.MaxValue)]
    public void WidthAndSequenceMustBeBounded(int digits, long sequence)
    {
        Invalid(() => PurchaseOrderNumber.Format("{NR}", digits, sequence, Day));
        Invalid(() => SupplierMasterNumber.Format("{NR}", digits, sequence));
    }
}
