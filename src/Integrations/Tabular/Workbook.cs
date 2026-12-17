using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace CraftOS.Integrations;

internal static partial class Workbook
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Package = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Types = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string Sheet = "xl/worksheets/sheet1.xml";
    private const string Book = "xl/workbook.xml";
    private const string Relationships = "xl/_rels/workbook.xml.rels";
    private const string BookType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private const int MaxExpanded = 4 * 1024 * 1024;
    private static readonly HashSet<string> Parts =
    [
        "[Content_Types].xml", "_rels/.rels", Book, Sheet, Relationships, "xl/sharedStrings.xml",
        "xl/styles.xml", "xl/theme/theme1.xml", "docProps/core.xml", "docProps/app.xml"
    ];

    [GeneratedRegex(@"_(?=[xX][0-9a-fA-F]{4}_)")]
    private static partial Regex EscapedText();

    public static byte[] Write(IEnumerable<string[]> rows)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            void Part(string name, XElement root)
            {
                using var output = archive.CreateEntry(name).Open();
                root.Save(output, SaveOptions.DisableFormatting);
            }
            static XElement Link(string kind, string target) =>
                new(Package + "Relationships", new XElement(Package + "Relationship", new XAttribute("Id", "rId1"),
                    new XAttribute("Type", Office.NamespaceName + "/" + kind), new XAttribute("Target", target)));
            Part("[Content_Types].xml", new(Types + "Types",
                new XElement(Types + "Default", new XAttribute("Extension", "rels"),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(Types + "Default", new XAttribute("Extension", "xml"),
                    new XAttribute("ContentType", "application/xml")),
                new XElement(Types + "Override", new XAttribute("PartName", "/" + Book),
                    new XAttribute("ContentType", BookType)),
                new XElement(Types + "Override", new XAttribute("PartName", "/" + Sheet),
                    new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"))));
            Part("_rels/.rels", Link("officeDocument", Book));
            Part(Relationships, Link("worksheet", "worksheets/sheet1.xml"));
            Part(Book, new(Main + "workbook", new XAttribute(XNamespace.Xmlns + "r", Office),
                new XElement(Main + "sheets", new XElement(Main + "sheet", new XAttribute("name", "Stammdaten"),
                    new XAttribute("sheetId", 1), new XAttribute(Office + "id", "rId1")))));
            Part(Sheet, new(Main + "worksheet", new XElement(Main + "sheetData",
                rows.Select((row, i) => new XElement(Main + "row", new XAttribute("r", i + 1),
                    row.Select((data, j) => new XElement(Main + "c", new XAttribute("r", Address(i, j)),
                        new XAttribute("t", "inlineStr"), new XElement(Main + "is", new XElement(Main + "t",
                            new XAttribute(XNamespace.Xml + "space", "preserve"),
                            EscapedText().Replace(data, "_x005F_"))))))))));
        }
        return buffer.ToArray();
    }

    private static string Address(int row, int column) => $"{(char)('A' + column)}{row + 1}";

    private static XElement Parse(ZipArchiveEntry entry, ref int remaining)
    {
        if (entry.Length > remaining || entry.Length == 0) throw new TableException();
        remaining -= (int)entry.Length;
        using var input = entry.Open();
        var data = new byte[(int)entry.Length];
        input.ReadExactly(data);
        if (input.ReadByte() != -1) throw new TableException();
        using var stream = new MemoryStream(data);
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxExpanded
        };
        using (var xml = XmlReader.Create(stream, settings))
        {
            var elements = 0;
            while (xml.Read())
            {
                if (xml.Depth > 32 || xml.AttributeCount > 64 || ++elements > 50000) throw new TableException();
            }
        }
        stream.Position = 0;
        using var reader = XmlReader.Create(stream, settings);
        return XElement.Load(reader, LoadOptions.PreserveWhitespace);
    }

    private static void CheckLayout(Dictionary<string, XElement> parts)
    {
        if (!parts.TryGetValue("[Content_Types].xml", out var types) ||
            !parts.TryGetValue("_rels/.rels", out var top) ||
            !parts.TryGetValue(Book, out var book) || !parts.TryGetValue(Relationships, out var links) ||
            !parts.TryGetValue(Sheet, out var sheet) ||
            !types.Elements(Types + "Override").Any(x => (string?)x.Attribute("PartName") == "/" + Book &&
                (string?)x.Attribute("ContentType") == BookType) ||
            parts.Values.Any(root => root.DescendantsAndSelf().Any(x =>
                x.Name.LocalName is "f" or "formula" or "definedName" or "externalReference" or "hyperlink" ||
                x.Attribute("TargetMode") is not null)) ||
            !top.Elements(Package + "Relationship").Any(x => (string?)x.Attribute("Type") == Office.NamespaceName + "/officeDocument"
                && (string?)x.Attribute("Target") is Book or "/xl/workbook.xml") ||
            book.Name != Main + "workbook" || sheet.Name != Main + "worksheet" ||
            sheet.Elements(Main + "sheetData").Count() != 1)
            throw new TableException();
        var pages = book.Descendants(Main + "sheet").ToArray();
        var targets = links.Elements(Package + "Relationship")
            .Where(x => (string?)x.Attribute("Type") == Office.NamespaceName + "/worksheet").ToArray();
        if (pages.Length != 1 || (string?)pages[0].Attribute("state") is not (null or "visible") ||
            targets.Length != 1 || (string?)targets[0].Attribute("Target") is not ("worksheets/sheet1.xml" or "/xl/worksheets/sheet1.xml") ||
            (string?)pages[0].Attribute(Office + "id") is not string id || (string?)targets[0].Attribute("Id") != id)
            throw new TableException();
    }

    private static string Text(XElement element)
    {
        if (element.Elements().Count() != 1 || element.Element(Main + "t") is not { HasElements: false } text)
            throw new TableException();
        if (text.Value.Length > 2400) throw new TableException();
        var value = XmlConvert.DecodeName(text.Value);
        return value.Length > 300 ? throw new TableException() : value;
    }

    public static string[][] Read(byte[] data, int columns)
    {
        using var archive = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
        if (archive.Entries.Count > Parts.Count) throw new TableException();
        var parts = new Dictionary<string, XElement>();
        var remaining = MaxExpanded;
        foreach (var entry in archive.Entries)
        {
            if (!Parts.Contains(entry.FullName) || parts.ContainsKey(entry.FullName)) throw new TableException();
            parts.Add(entry.FullName, Parse(entry, ref remaining));
        }
        CheckLayout(parts);
        var pool = parts.TryGetValue("xl/sharedStrings.xml", out var strings)
            ? strings.Elements(Main + "si").Select(Text).ToArray() : [];
        var result = new List<string[]>();
        foreach (var row in parts[Sheet].Element(Main + "sheetData")!.Elements())
        {
            var line = result.Count + 1;
            if (line > TabularFile.MaxRows + 1 || row.Name != Main + "row" ||
                (string?)row.Attribute("r") != line.ToString(CultureInfo.InvariantCulture) ||
                (string?)row.Attribute("hidden") is "1" or "true") throw new TableException(line);
            var values = Enumerable.Repeat("", columns).ToArray();
            var seen = new HashSet<int>();
            foreach (var cell in row.Elements())
            {
                var point = (string?)cell.Attribute("r");
                if (cell.Name != Main + "c" || string.IsNullOrEmpty(point) || point[0] - 'A' is < 0 ||
                    point[0] - 'A' >= columns || point != Address(line - 1, point[0] - 'A') ||
                    !seen.Add(point[0] - 'A') || cell.Elements().Count() > 1)
                    throw new TableException(line);
                var value = cell.Element(Main + "v");
                values[point[0] - 'A'] = (string?)cell.Attribute("t") switch
                {
                    "inlineStr" when cell.Element(Main + "is") is { } inline => Text(inline),
                    "s" when value is { HasElements: false } && int.TryParse(value.Value, NumberStyles.None,
                        CultureInfo.InvariantCulture, out var index) && index >= 0 && index < pool.Length => pool[index],
                    null or "inlineStr" or "n" when !cell.HasElements => "",
                    _ => throw new TableException(line)
                };
            }
            result.Add(values);
        }
        return result.ToArray();
    }
}
