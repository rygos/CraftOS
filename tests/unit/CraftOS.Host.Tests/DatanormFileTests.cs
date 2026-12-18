using System.Text;
using CraftOS.Integrations;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class DatanormFileTests
{
    private static readonly string V4 = "V 181226".PadRight(123) + "04EUR";
    private const string V5 = "V;050;A;20261218;EUR;Katalog;;;;;;;;;;";
    private const string Article4 = "A;N;0012;00;Bügel;für Rohr;1;2;Stck;3210;A1;300;;";
    private const string Article5 = "A;N;0012;Bügel;für Rohr;PCE;2;25;3210;A1;300;;;;;;M-012;;;;;;;;;;;;;";
    private const string End = "E;3;Test;";

    private static DatanormSheet Read(params string[] lines) =>
        DatanormFile.Read(CodePagesEncodingProvider.Instance.GetEncoding(850)!.GetBytes(string.Join("\r\n", lines)));

    [Theory]
    [InlineData("0", 1)]
    [InlineData("1", 10)]
    [InlineData("2", 100)]
    [InlineData("3", 1000)]
    public void ReadCodedPriceUnitsAndDosText(string code, int quantity)
    {
        var file = Read(V4, Article4.Replace(";2;Stck", ";" + code + ";Stck"), "\u001a");
        Assert.Empty(file.Issues);
        Assert.Equal(4, file.Version);
        Assert.Equal("EUR", file.Currency);
        Assert.Equal(new DateOnly(2026, 12, 18), file.Issued);
        Assert.Equal(new DatanormArticle(2, "0012", "0012", "Bügel für Rohr", "Stck", true, quantity,
            "32.10", "A1"), Assert.Single(file.Articles));
    }

    [Fact]
    public void ReadDirectPriceUnitAndMakerNumber()
    {
        var file = Read(V5, Article5, End);
        Assert.Empty(file.Issues);
        Assert.Equal(5, file.Version);
        Assert.Equal(new DateOnly(2026, 12, 18), file.Issued);
        Assert.Equal(new DatanormArticle(2, "0012", "M-012", "Bügel für Rohr", "PCE", false, 25,
            "32.10", "A1"), Assert.Single(file.Articles));
    }

    [Fact]
    public void AdditionalTextIsCountedWithoutChangingTheArticle()
    {
        var file = Read(V4, "T;N;L1;;1;;Zeile eins;2;;Zeile zwei;", Article4, "B;N;0012;TEST;;;;;;;;;;;;;");
        Assert.Empty(file.Issues);
        Assert.Equal(2, file.Supplementary);
        Assert.Equal(3, Assert.Single(file.Articles).Line);
    }

    [Fact]
    public void IsolateDosSymbolsInSkippedLongText()
    {
        var file = Read(V4, "T;N;L1;;1;;Auf\u001f;2;;Oben\tunten;", Article4);
        Assert.Empty(file.Issues);
        Assert.Equal(1, file.Supplementary);
        Assert.Equal(3, Assert.Single(file.Articles).Line);
        Assert.Equal("character", Assert.Single(Read(V4, Article4.Replace("Bügel", "X\u001fY")).Issues).Code);
        Assert.Equal("character", Assert.Single(Read(V4, "T;N;L\u001f;;1;;Auf;2;;Ab;", Article4).Issues).Code);
        Assert.Equal("character", Assert.Single(Read(V4, "T;N;L1;;1;;Auf\0;2;;Ab;", Article4).Issues).Code);
    }

    [Theory]
    [InlineData("V;060;A;20261218;EUR;", "version")]
    [InlineData("V;050;R;20261218;EUR;", "header")]
    [InlineData("V;050;A;20260229;EUR;", "date")]
    [InlineData("V;050;A;20261218;DEM;", "currency")]
    [InlineData("V 18122604EUR", "length")]
    [InlineData("A;N;123;", "header")]
    public void RefuseWrongFile(string header, string error)
    {
        var file = Read(header, Article5, End);
        Assert.Empty(file.Articles);
        Assert.Equal(new DatanormIssue(1, error), Assert.Single(file.Issues));
    }

    [Theory]
    [InlineData("3210", "32.10", "price")]
    [InlineData("3210", "0", "price")]
    [InlineData(";25;", ";-2;", "quantity")]
    [InlineData(";PCE;", ";;", "unit")]
    [InlineData(";2;25;", ";9;25;", "price-type")]
    [InlineData("0012", "1234567890123456", "number")]
    [InlineData("Bügel", "12345678901234567890123456789012345678901", "text")]
    [InlineData(";N;", ";L;", "action")]
    [InlineData("A;", "P;", "record")]
    public void ReportSourceLine(string field, string change, string code)
    {
        var file = Read(V5, Article5.Replace(field, change), End);
        Assert.Empty(file.Articles);
        Assert.Equal(new DatanormIssue(2, code), Assert.Single(file.Issues));
    }

    [Fact]
    public void RejectMissingOrWrongEndCount()
    {
        Assert.Equal("end", Assert.Single(Read(V5, Article5).Issues).Code);
        Assert.Equal("end", Assert.Single(Read(V5, Article5, "E;4;Test;").Issues).Code);
        Assert.Equal("end", Assert.Single(Read(V5, End, Article5).Issues).Code);
    }

    [Fact]
    public void RejectAllRowsAndDoNotEchoValues()
    {
        var file = Read(V4, Article4, "A;N;private;", Article4, new string('x', 513));
        Assert.Empty(file.Articles);
        Assert.Equal([new DatanormIssue(3, "length"), new(4, "ambiguous"), new(5, "length")], file.Issues);
    }

    [Fact]
    public void BoundSizeAndNumberOfRecords()
    {
        Assert.Equal("size", Assert.Single(DatanormFile.Read([]).Issues).Code);
        Assert.Equal("size", Assert.Single(DatanormFile.Read(new byte[DatanormFile.MaxBytes + 1]).Issues).Code);
        Assert.Equal("limit", Assert.Single(Read(new string('\n', 65001)).Issues).Code);
        var rows = Enumerable.Range(0, DatanormFile.MaxArticles + 1)
            .Select(i => Article4.Replace("0012", $"M{i}")).Prepend(V4).ToArray();
        Assert.Equal("limit", Assert.Single(Read(rows).Issues).Code);
    }
}
