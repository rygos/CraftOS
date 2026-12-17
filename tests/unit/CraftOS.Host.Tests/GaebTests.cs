using System.Text;
using CraftOS.Context;
using CraftOS.Sales;
using CraftOS.Sales.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class GaebTests
{
    private const string Source = """
        <GAEB xmlns="http://www.gaeb.de/GAEB_DA_XML/DA81/3.3">
          <GAEBInfo><Version>3.3</Version><VersDate>2021-05</VersDate><Date>2024-02-29</Date></GAEBInfo>
          <Award><DP>81</DP><BoQ ID="LV">
            <BoQInfo><Name>G12</Name><LblBoQ>Innenausbau</LblBoQ><OutlCompl>OutTxt</OutlCompl>
              <BoQBkdn><Type>Item</Type><Length>5</Length><Num>No</Num><Alignment>left</Alignment></BoQBkdn>
            </BoQInfo>
            <BoQBody><Itemlist><Item ID="L1" RNoPart="A_100"><Qty>0.001</Qty><QU>m³</QU>
              <Description><OutlineText><OutlTxt><TextOutlTxt><span>Eiche &amp; Esche</span></TextOutlTxt>
              </OutlTxt></OutlineText></Description>
            </Item></Itemlist></BoQBody>
          </BoQ></Award>
        </GAEB>
        """;

    private static GaebInspection Check(string xml) => GaebXml.Inspect(Encoding.UTF8.GetBytes(xml));

    [Fact]
    public void FlatScheduleHasNoInventedLevelAndUsesInvariantQuantityAndEscapedText()
    {
        var document = Check(Source).Document!;
        var line = Assert.Single(document.Lines);
        Assert.Equal("A_100", line.Number);
        Assert.Equal("0.001", line.Quantity);
        Assert.Equal("Eiche & Esche", line.Label);
        Assert.Null(document.Project);
        var next = GaebXml.Inspect(GaebXml.Write(document, 83)).Document!;
        Assert.Equal(83, next.Phase);
        Assert.Equal(document.Levels, next.Levels);
        Assert.Equal(line, Assert.Single(next.Lines));
        Assert.Throws<ModuleException>(() => GaebXml.Write(document, 84));
    }

    [Fact]
    public void LongTextOnlyKeepsParagraphBoundariesAndHasNoInventedOutline()
    {
        var input = Source.Replace("OutTxt", "DetailTxt")
            .Replace("<OutlineText><OutlTxt><TextOutlTxt>", "<CompleteText><DetailTxt><Text><p>")
            .Replace("</TextOutlTxt>", "</p><p><span>Geölt</span></p></Text>")
            .Replace("</OutlTxt></OutlineText>", "</DetailTxt></CompleteText>");
        var item = Check(input).Document!;
        var position = Assert.Single(item.Lines);
        Assert.Null(position.Label);
        Assert.Equal("Eiche & Esche\nGeölt", position.Detail);
        Assert.Equal(position, Assert.Single(GaebXml.Inspect(GaebXml.Write(item, 81)).Document!.Lines));
    }

    [Theory]
    [InlineData("A_100", "A.100", "number")]
    [InlineData("A_100", "00000", "number")]
    [InlineData("2024-02-29", "2025-02-29", "value")]
    [InlineData("<Length>5", "<Length>15", "levels")]
    [InlineData("<Num>No", "<Num>Yes", "number")]
    [InlineData("0.001", "0.000", "quantity")]
    [InlineData("0.001", "1,23", "quantity")]
    [InlineData("0.001", "100000000", "quantity")]
    [InlineData("0.001", "1e2", "quantity")]
    [InlineData("<Qty>", "<Qty xmlns=\"urn:test\">", "namespace")]
    [InlineData("<Qty>", "<Qty>1</Qty><Qty>", "structure")]
    [InlineData("<span>", "<span style=\"unused\">", "description")]
    [InlineData("L1", "LV", "identifier")]
    [InlineData("<Item ", "<Item RNoIndex=\"X\" ", "number")]
    [InlineData("<Item ", "<Item Extra=\"1\" ", "structure")]
    public void UnsupportedInputNeverExposesAPartialDraft(string token, string bad, string code)
    {
        var result = Check(Source.Replace(token, bad));
        Assert.Equal(new GaebInspection(code, null, null), result);
    }

    [Fact]
    public void RejectsUnboundedTreesDocumentDeclarationsAndBrokenEncodings()
    {
        Assert.Equal("size", GaebXml.Inspect(null).Issue);
        Assert.Equal("size", GaebXml.Inspect(new byte[1_048_577]).Issue);
        Assert.Equal("xml", GaebXml.Inspect([0xFF, 0xFE]).Issue);
        Assert.Equal("xml", Check("<?xml version=\"1.0\" encoding=\"utf-16\"?>" + Source).Issue);
        Assert.Equal("xml", Check("<!DOCTYPE GAEB>" + Source).Issue);
        Assert.Equal("xml", Check("<?guide unused?>" + Source).Issue);
        Assert.Equal("size", Check(string.Concat(Enumerable.Repeat("<a>", 34)) + Source +
            string.Concat(Enumerable.Repeat("</a>", 34))).Issue);
        Assert.Equal("size", Check("<a>" + string.Concat(Enumerable.Repeat("<a/>", 40_001)) + "</a>").Issue);
    }

    [Fact]
    public void CorrectionsAreBoundToOneExistingPositionAndNeverRoundAnInvalidQuantity()
    {
        var source = Check(Source).Document!;
        var change = new GaebChange("L1", "99999999.999", "lfdm");
        var revised = GaebXml.Change(source, [change]);
        Assert.Equal("0.001", source.Lines[0].Quantity);
        Assert.Equal(change.Quantity, revised.Lines[0].Quantity);
        Assert.Equal(change.Unit, revised.Lines[0].Unit);
        Assert.Throws<ModuleException>(() => GaebXml.Change(source, [change, change]));
        Assert.Throws<ModuleException>(() => GaebXml.Change(source, [change with { Quantity = "0.0001" }]));
        Assert.Throws<ModuleException>(() => GaebXml.Change(source, [change with { Unit = "m\u0001" }]));
        Assert.Throws<ModuleException>(() => GaebXml.Change(source, [change with { Id = "missing" }]));
        Assert.Throws<ModuleException>(() => GaebXml.Change(source, [change with { Quantity = "0.001", Unit = "m³" }]));
    }
}
