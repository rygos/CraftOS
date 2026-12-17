using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using CraftOS.Sales.Contracts.V1;

namespace CraftOS.Sales;

public static partial class GaebXml
{
    private const int MaxBytes = 1_048_576;
    private const string Prefix = "http://www.gaeb.de/GAEB_DA_XML/DA";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private sealed class Rejected(string code) : Exception
    {
        public string Code { get; } = code;
    }

    private static void Require(bool valid, string code = "structure")
    {
        if (!valid) throw new Rejected(code);
    }

    public static GaebInspection Inspect(byte[]? file)
    {
        if (file is not { Length: > 0 and <= MaxBytes }) return new("size", null, null);
        try
        {
            var document = Parse(Load(file));
            var normalized = Write(document, document.Phase);
            Require(normalized.Length <= MaxBytes, "size");
            Load(normalized);
            return new(null, Convert.ToHexString(SHA256.HashData(file)), document);
        }
        catch (Rejected error) { return new(error.Code, null, null); }
        catch (Exception error) when (error is XmlException or DecoderFallbackException)
        {
            return new("xml", null, null);
        }
    }

    private static XElement Load(byte[] file)
    {
        var text = Utf8.GetString(file);
        if (text[0] == '\uFEFF') text = text[1..];
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxBytes,
            IgnoreComments = true
        };
        // Bound the tree before materializing any elements or walking the hierarchy.
        using (var probe = XmlReader.Create(new StringReader(text), settings))
        {
            var nodes = 0;
            while (probe.Read())
            {
                Require(++nodes <= 40_000 && probe.Depth <= 32 && probe.AttributeCount <= 12, "size");
                Require(probe.NodeType != XmlNodeType.ProcessingInstruction, "xml");
            }
        }
        using var reader = XmlReader.Create(new StringReader(text), settings);
        var source = XDocument.Load(reader);
        if (source.Declaration?.Encoding is { } encoding)
            Require(encoding.Equals("utf-8", StringComparison.OrdinalIgnoreCase), "xml");
        var root = source.Root ?? throw new Rejected("xml");
        Require(root.Name.LocalName == "GAEB" && root.Descendants().All(x => x.Name.Namespace == root.Name.Namespace),
            "namespace");
        return root;
    }

    private static GaebDocument Parse(XElement root)
    {
        var ns = root.Name.Namespace;
        var (phase, version) = ns.NamespaceName switch
        {
            Prefix + "81/3.3" => (81, "3.3"),
            Prefix + "83/3.3" => (83, "3.3"),
            Prefix + "81/3.4" => (81, "3.4"),
            Prefix + "83/3.4" => (83, "3.4"),
            _ => throw new Rejected("namespace")
        };
        Shape(root, "GAEBInfo PrjInfo? Award");
        var header = Child(root, "GAEBInfo");
        Shape(header, "Version VersDate Date Time? ProgSystem? ProgName?");
        Require(Field(header, "Version", 10) == version && Field(header, "VersDate", 10) == Release(version),
            "version");
        var date = Date(header, "Date");
        if (Optional(header, "Time", 16) is { } time)
            Require(TimeOnly.TryParseExact(time, ["HH:mm:ss", "HH:mm:ss.FFFFFFF"],
                CultureInfo.InvariantCulture, DateTimeStyles.None, out _), "value");
        Optional(header, "ProgSystem", 60);
        Optional(header, "ProgName", 60);

        GaebProject? project = null;
        if (root.Element(ns + "PrjInfo") is { } details)
        {
            Shape(details, "NamePrj? LblPrj? Cur CurLbl?");
            project = new(Optional(details, "NamePrj", 60), Optional(details, "LblPrj", 100), Field(details, "Cur", 4),
                Optional(details, "CurLbl", 50));
        }
        var award = Child(root, "Award");
        Shape(award, "DP BoQ");
        Require(Field(award, "DP", 2) == phase.ToString(CultureInfo.InvariantCulture), "phase");
        var boq = Child(award, "BoQ");
        Shape(boq, "BoQInfo BoQBody", "ID");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var id = Identifier(boq, ids);
        var info = Child(boq, "BoQInfo");
        Shape(info, "Name LblBoQ Date? OutlCompl BoQBkdn+");
        var mode = Field(info, "OutlCompl", 16);
        Require(mode is "OutTxt" or "DetailTxt" or "AllTxt", "description");
        var levels = ReadLevels(info);
        var lines = new List<GaebLine>();
        var counters = new Limits();
        ReadBody(Child(boq, "BoQBody"), 0, "", levels, mode, ids, lines, counters);
        return new(version, phase, date, project, id, Field(info, "Name", 20), Field(info, "LblBoQ", 60),
            info.Element(ns + "Date") == null ? null : Date(info, "Date"), mode, levels, lines.ToArray());
    }

    private static string Release(string version) => version == "3.4" ? "2026-09" : "2021-05";

    private static XElement Child(XElement parent, string name) =>
        parent.Element(parent.Name.Namespace + name) ?? throw new Rejected("structure");

    private static string Date(XElement parent, string name)
    {
        var text = Field(parent, name, 10);
        Require(DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            "value");
        return text;
    }

    private static string Identifier(XElement node, HashSet<string> ids)
    {
        var id = node.Attribute("ID")?.Value ?? "";
        Require(id.Length is >= 1 and <= 128 && ids.Add(id), "identifier");
        try { return XmlConvert.VerifyNCName(id); }
        catch (XmlException) { throw new Rejected("identifier"); }
    }

    private static string? Optional(XElement parent, string name, int maximum) =>
        parent.Element(parent.Name.Namespace + name) != null ? Field(parent, name, maximum) : null;

    private static string Field(XElement parent, string name, int maximum)
    {
        var node = Child(parent, name);
        Require(!node.HasElements && !node.Attributes().Any(a => !a.IsNamespaceDeclaration));
        var value = node.Value.Trim();
        Require(value.Length > 0 && value.Length <= maximum && !value.Any(char.IsControl), "value");
        return value;
    }

    // Only the declared order, multiplicities and attributes of this interchange profile are accepted.
    private static void Shape(XElement node, string sequence, string attributes = "")
    {
        var allowed = attributes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Require(node.Attributes().All(a => a.IsNamespaceDeclaration ||
            (a.Name.Namespace == XNamespace.None && allowed.Contains(a.Name.LocalName))));
        Require(!node.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)));
        var children = node.Elements().Select(e => e.Name.LocalName).ToArray();
        var index = 0;
        foreach (var token in sequence.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = token.TrimEnd('?', '+');
            var found = index < children.Length && children[index] == name;
            if (found) index++;
            else Require(token.EndsWith('?'));
            if (token.EndsWith('+'))
                while (index < children.Length && children[index] == name) index++;
        }
        Require(index == children.Length);
    }
}
