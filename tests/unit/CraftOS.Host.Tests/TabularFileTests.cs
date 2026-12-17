using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using CraftOS.Integrations;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class TabularFileTests
{
    private static readonly string[] Header = ["Nummer", "Name"];

    [Theory]
    [InlineData("csv")]
    [InlineData("json")]
    [InlineData("xlsx")]
    public void TextRemainsText(string format)
    {
        string[][] rows =
        [
            ["001", "Grüße; \"Mühle\""], ["AB", ""], ["C", " +49 1234"], ["D", "=17"],
            ["E", "@Text"], ["F", "~-4"], ["G", "A_x000A_"], ["H", "🔧"], ["I", "＝Vollbreite"]
        ];
        var bytes = TabularFile.Write(format, Header, rows);
        var actual = TabularFile.Read(format, Header, bytes);
        Assert.Equal(rows.Length, actual.Length);
        for (var i = 0; i < rows.Length; i++) Assert.Equal(rows[i], actual[i]);
        if (format == "csv")
        {
            var text = Encoding.UTF8.GetString(bytes);
            Assert.Contains("\"~=17\"", text);
            Assert.Contains("\"~ +49 1234\"", text);
            Assert.Contains("\"~＝Vollbreite\"", text);
        }
    }

    [Theory]
    [InlineData("csv", "Nummer;Name\r\nN;\"unterbrochen")]
    [InlineData("csv", "Nummer;Name\r\nN;=Test")]
    [InlineData("csv", "Nummer;Name\r\nN;Name;Mehr")]
    [InlineData("json", "[{\"Nummer\":\"1\",\"Nummer\":\"2\"}]")]
    [InlineData("json", "[{\"Nummer\":1,\"Name\":\"A\"}]")]
    [InlineData("json", "[{\"Nummer\":\"1\",\"Name\":null}]")]
    [InlineData("json", "[{\"Nummer\":\"1\",\"Name\":\"\\uD800\"}]")]
    public void InvalidTablesFailClosed(string format, string text) =>
        Assert.Throws<TableException>(() => TabularFile.Read(format, Header, Encoding.UTF8.GetBytes(text)));

    private static byte[] Edit(Action<ZipArchive> edit)
    {
        using var buffer = new MemoryStream();
        buffer.Write(TabularFile.Write("xlsx", Header, [["007", "Brücke"]]));
        buffer.Position = 0;
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, true)) edit(zip);
        return buffer.ToArray();
    }

    private static void ReplaceSheet(ZipArchive zip, Action<XElement, XNamespace> edit)
    {
        var sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!;
        using var stream = sheet.Open();
        var root = XElement.Load(stream);
        edit(root, root.Name.Namespace);
        stream.SetLength(0);
        stream.Position = 0;
        root.Save(stream);
    }

    [Fact]
    public void ReadsReferencedSharedStrings()
    {
        var data = Edit(zip =>
        {
            ReplaceSheet(zip, (root, ns) =>
            {
                var cell = root.Descendants(ns + "c").Last();
                cell.SetAttributeValue("t", "s");
                cell.ReplaceNodes(new XElement(ns + "v", "0"));
            });
            using var output = zip.CreateEntry("xl/sharedStrings.xml").Open();
            output.Write("""<sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><si><t>Brücke</t></si></sst>"""u8);
        });
        Assert.Equal(["007", "Brücke"], TabularFile.Read("xlsx", Header, data)[0]);
    }

    [Theory]
    [InlineData("hyperlink")]
    [InlineData("f")]
    [InlineData("definedName")]
    public void ActiveContentRejectsWholeWorkbook(string element)
    {
        var data = Edit(zip => ReplaceSheet(zip, (root, ns) =>
            root.Descendants(ns + "c").Last().Add(new XElement(ns + element, "1+2"))));
        Assert.Throws<TableException>(() => TabularFile.Read("xlsx", Header, data));
    }

    [Fact]
    public void RejectsUnusedPartsDuplicateCellsAndExcessiveExpansion()
    {
        var extra = Edit(zip => zip.CreateEntry("xl/vbaProject.bin"));
        var duplicate = Edit(zip => ReplaceSheet(zip, (root, ns) =>
            root.Descendants(ns + "c").Last().SetAttributeValue("r", "A2")));
        var excess = Edit(zip =>
        {
            using var output = zip.CreateEntry("xl/styles.xml").Open();
            output.Write(new byte[4 * 1024 * 1024]);
        });
        foreach (var data in new[] { extra, duplicate, excess })
            Assert.Throws<TableException>(() => TabularFile.Read("xlsx", Header, data));
    }
}
