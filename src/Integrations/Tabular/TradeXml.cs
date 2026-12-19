using System.Xml;
using System.Xml.Linq;

namespace CraftOS.Integrations;

internal static class TradeXml
{
    internal static XElement Load(byte[] data, int limit)
    {
        if (data.Length == 0 || data.Length > limit) throw new InvalidDataException();
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = limit,
            IgnoreComments = true, IgnoreWhitespace = true
        };
        using var buffer = new MemoryStream(data, false);
        using (var scan = XmlReader.Create(buffer, settings))
        {
            var count = 0;
            while (scan.Read())
                if (scan.Depth > 16 || scan.AttributeCount > 8 || ++count > 160000 ||
                    scan.NodeType == XmlNodeType.ProcessingInstruction) throw new InvalidDataException();
        }
        buffer.Position = 0;
        using var reader = XmlReader.Create(buffer, settings);
        return XElement.Load(reader, LoadOptions.SetLineInfo);
    }

    internal static void Shape(this XElement parent, params string[] fields)
    {
        if (parent.Nodes().Any(x => x is not XElement)) throw new InvalidDataException();
        using var children = parent.Elements().GetEnumerator();
        var more = children.MoveNext();
        foreach (var name in fields)
        {
            var optional = name.EndsWith('?');
            var key = parent.Name.Namespace + (optional ? name[..^1] : name);
            if (more && children.Current.Name == key) more = children.MoveNext();
            else if (!optional) throw new InvalidDataException();
        }
        if (more) throw new InvalidDataException();
    }

    internal static XElement Child(this XElement parent, string name) =>
        parent.Element(parent.Name.Namespace + name) ?? throw new InvalidDataException();

    internal static string Field(this XElement parent, string name, int maximum = 100)
    {
        var node = parent.Child(name);
        if (node.HasElements || node.Value.Length > maximum || string.IsNullOrWhiteSpace(node.Value) ||
            node.Value.Any(char.IsControl)) throw new InvalidDataException();
        return node.Value.Trim();
    }

    internal static string? Optional(this XElement parent, string name, int maximum = 100) =>
        parent.Element(parent.Name.Namespace + name) == null ? null : parent.Field(name, maximum);

    internal static XElement[] Rows(this XElement parent, string name, int maximum)
    {
        var result = parent.Elements().Take(maximum + 1).ToArray();
        if (result.Length == 0 || result.Length > maximum || parent.Nodes().Any(x => x is not XElement) ||
            result.Any(x => x.Name != parent.Name.Namespace + name)) throw new InvalidDataException();
        return result;
    }
}
