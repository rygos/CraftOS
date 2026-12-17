using System.Globalization;
using System.Text;
using System.Xml.Linq;
using CraftOS.Sales.Contracts.V1;

namespace CraftOS.Sales;

public static partial class GaebXml
{
    private sealed class Limits
    {
        public int Groups;
        public int Items;
    }

    private static GaebLevel[] ReadLevels(XElement info)
    {
        var levels = new List<GaebLevel>();
        foreach (var node in info.Elements(info.Name.Namespace + "BoQBkdn"))
        {
            Require(levels.Count < 7, "levels");
            Shape(node, "Type LblBoQBkdn? Length Num Alignment?");
            var type = Field(node, "Type", 16);
            var label = Optional(node, "LblBoQBkdn", 40);
            var numeric = Field(node, "Num", 3);
            var alignment = Optional(node, "Alignment", 5);
            Require(int.TryParse(Field(node, "Length", 2), NumberStyles.None, CultureInfo.InvariantCulture,
                out var length) && length is >= 1 and <= 14, "levels");
            Require(numeric is "Yes" or "No" && alignment is null or "left" or "right", "levels");
            levels.Add(new(type, label, length, numeric == "Yes", alignment));
        }
        var groups = levels.TakeWhile(l => l.Type is "Lot" or "BoQLevel").Count();
        Require(groups <= 5 && levels.Sum(l => l.Length) <= 14 &&
            levels.Skip(1).All(l => l.Type != "Lot") && levels[0] is not { Type: "Lot", Label: not (null or "Los") } &&
            groups < levels.Count && levels[groups].Type == "Item" &&
            (levels.Count == groups + 1 || (levels.Count == groups + 2 && levels[^1] is { Type: "Index", Length: 1 })),
            "levels");
        return levels.ToArray();
    }

    private static string Part(XElement node, GaebLevel level, string attribute)
    {
        var value = node.Attribute(attribute)?.Value ?? "";
        Require(value.Length > 0 && value.Length <= level.Length &&
            value.All(c => level.Numeric ? char.IsAsciiDigit(c) : char.IsAsciiLetterOrDigit(c) || c == '_') &&
            (level.Type == "Index" || value.Any(c => c is not ('0' or '_'))), "number");
        return value;
    }

    private static void ReadBody(XElement body, int depth, string prefix, GaebLevel[] levels, string mode,
        HashSet<string> ids, List<GaebLine> lines, Limits counts)
    {
        var level = levels[depth];
        var group = level.Type != "Item";
        Shape(body, group ? "BoQCtgy+" : "Itemlist");
        var container = group ? body : Child(body, "Itemlist");
        if (!group) Shape(container, "Item+");
        var used = new HashSet<(string, string?)>();
        foreach (var node in container.Elements())
        {
            var id = Identifier(node, ids);
            var part = Part(node, level, "RNoPart");
            var number = prefix + part;
            string? index = null;
            if (!group && node.Attribute("RNoIndex") != null)
            {
                Require(levels[^1].Type == "Index", "number");
                index = Part(node, levels[^1], "RNoIndex");
                number += "." + index;
            }
            Require(used.Add((level.Numeric ? part.PadLeft(level.Length, '0') : part, index)), "number");
            if (group)
            {
                Require(++counts.Groups <= 250, "size");
                Shape(node, "LblTx BoQBody", "ID RNoPart");
                lines.Add(new(id, part, null, number, depth, Plain(Child(node, "LblTx"), 240), null, null, null));
                ReadBody(Child(node, "BoQBody"), depth + 1, number + ".", levels, mode, ids, lines, counts);
                continue;
            }

            Require(++counts.Items <= 500, "size");
            Shape(node, "Qty QU Description", "ID RNoPart RNoIndex");
            var quantity = Quantity(Field(node, "Qty", 16));
            var unit = Unit(Field(node, "QU", 4));
            var description = Child(node, "Description");
            Shape(description, mode == "OutTxt" ? "OutlineText" : "CompleteText");
            string? detail = null;
            if (mode != "OutTxt")
            {
                description = Child(description, "CompleteText");
                Shape(description, mode == "AllTxt" ? "DetailTxt OutlineText" : "DetailTxt");
                var block = Child(description, "DetailTxt");
                Shape(block, "Text");
                detail = Plain(Child(block, "Text"), 4_000);
            }
            string? label = null;
            if (mode != "DetailTxt")
            {
                var outline = Child(description, "OutlineText");
                Shape(outline, "OutlTxt");
                var text = Child(outline, "OutlTxt");
                Shape(text, "TextOutlTxt");
                label = Plain(Child(text, "TextOutlTxt"), 500);
            }
            lines.Add(new(id, part, index, number, depth, label, detail, quantity, unit));
        }
    }

    private static string Quantity(string? input)
    {
        if (input is not { Length: > 0 and <= 16 }) throw new Rejected("quantity");
        var parts = input.Split('.');
        Require(parts.Length <= 2 && parts[0].Length is >= 1 and <= 8 && parts[0].All(char.IsAsciiDigit) &&
            (parts.Length == 1 || (parts[1].Length is >= 1 and <= 3 && parts[1].All(char.IsAsciiDigit))),
            "quantity");
        var value = decimal.Parse(input, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        Require(value > 0, "quantity");
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static string Unit(string? input)
    {
        if (input is not { Length: >= 1 and <= 4 } || input.Trim() != input ||
            input.Any(c => char.IsControl(c) || !System.Xml.XmlConvert.IsXmlChar(c)))
            throw new Rejected("unit");
        return input;
    }

    private static string Plain(XElement node, int limit)
    {
        var result = new StringBuilder();
        void Append(XElement parent, bool allowParagraph)
        {
            Require(parent.Attributes().All(a => a.IsNamespaceDeclaration), "description");
            foreach (var child in parent.Nodes())
            {
                if (child is XText whitespace && string.IsNullOrWhiteSpace(whitespace.Value)) continue;
                if (child is not XElement e || e.Attributes().Any(a => !a.IsNamespaceDeclaration))
                    throw new Rejected("description");
                switch (e.Name.LocalName)
                {
                    case "p" when allowParagraph:
                        if (result.Length > 0 && result[^1] != '\n') result.Append('\n');
                        Append(e, false);
                        result.Append('\n');
                        break;
                    case "span" when !e.HasElements:
                        result.Append(e.Value);
                        break;
                    case "br" when !e.Nodes().Any():
                        result.Append('\n');
                        break;
                    default: throw new Rejected("description");
                }
            }
        }
        Append(node, true);
        var value = result.ToString().Trim();
        Require(value.Length > 0 && value.Length <= limit &&
            !value.Any(c => char.IsControl(c) && c != '\n'), "description");
        return value;
    }
}
