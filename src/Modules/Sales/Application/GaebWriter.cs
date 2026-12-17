using System.Xml.Linq;
using CraftOS.Sales.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Sales;

public static partial class GaebXml
{
    public static GaebDocument Change(GaebDocument document, GaebChange[]? input)
    {
        if (input is not { Length: >= 1 and <= 500 }) throw Invalid();
        var edits = new Dictionary<string, GaebChange>(StringComparer.Ordinal);
        foreach (var edit in input)
            if (edit?.Id is not { Length: > 0 and <= 128 } id || !edits.TryAdd(id, edit)) throw Invalid();
        try
        {
            var lines = document.Lines.Select(line =>
            {
                if (!edits.Remove(line.Id, out var edit)) return line;
                if (line.Quantity == null) throw Invalid();
                return line with { Quantity = Quantity(edit.Quantity), Unit = Unit(edit.Unit) };
            }).ToArray();
            if (edits.Count > 0 || lines.SequenceEqual(document.Lines)) throw Invalid();
            var revised = document with { Lines = lines };
            if (Write(revised, revised.Phase).Length > MaxBytes) throw Invalid();
            return revised;
        }
        catch (Rejected) { throw Invalid(); }
    }

    public static byte[] Write(GaebDocument document, int phase)
    {
        if (phase is not (81 or 83)) throw Invalid();
        XNamespace ns = Prefix + phase + "/" + document.Version;
        XElement? OptionalText(string name, string? value) => value == null ? null : new XElement(ns + name, value);
        XElement Text(string name, string value)
        {
            var text = new XElement(ns + name);
            foreach (var line in value.Split('\n'))
            {
                if (text.HasElements) text.Add(new XElement(ns + "br"));
                text.Add(new XElement(ns + "span", line));
            }
            return text;
        }

        XElement Description(GaebLine line)
        {
            var outline = line.Label == null ? null :
                new XElement(ns + "OutlineText", new XElement(ns + "OutlTxt", Text("TextOutlTxt", line.Label)));
            var block = line.Detail == null ? outline : new XElement(ns + "CompleteText",
                new XElement(ns + "DetailTxt", Text("Text", line.Detail)), outline);
            return new(ns + "Description", block);
        }

        var cursor = 0;
        XElement Body(int depth)
        {
            var body = new XElement(ns + "BoQBody");
            var list = new XElement(ns + "Itemlist");
            while (cursor < document.Lines.Length && document.Lines[cursor].Depth == depth)
            {
                var line = document.Lines[cursor++];
                var id = new XAttribute("ID", line.Id);
                var part = new XAttribute("RNoPart", line.Part);
                if (line.Quantity == null)
                {
                    body.Add(new XElement(ns + "BoQCtgy", id, part, Text("LblTx", line.Label!), Body(depth + 1)));
                }
                else
                {
                    list.Add(new XElement(ns + "Item", id, part,
                        line.Index == null ? null : new XAttribute("RNoIndex", line.Index),
                        new XElement(ns + "Qty", line.Quantity), new XElement(ns + "QU", line.Unit), Description(line)));
                }
            }
            if (list.HasElements) body.Add(list);
            return body;
        }

        var header = new XElement(ns + "GAEBInfo", new XElement(ns + "Version", document.Version),
            new XElement(ns + "VersDate", Release(document.Version)), new XElement(ns + "Date", document.Date),
            new XElement(ns + "ProgName", "CraftOS"));
        var project = document.Project is { } p ? new XElement(ns + "PrjInfo",
            OptionalText("NamePrj", p.Code), OptionalText("LblPrj", p.Title),
            new XElement(ns + "Cur", p.Currency), OptionalText("CurLbl", p.CurrencyName)) : null;
        var info = new XElement(ns + "BoQInfo", new XElement(ns + "Name", document.Name),
            new XElement(ns + "LblBoQ", document.Title), OptionalText("Date", document.Issued),
            new XElement(ns + "OutlCompl", document.TextMode),
            document.Levels.Select(level => new XElement(ns + "BoQBkdn",
                new XElement(ns + "Type", level.Type), OptionalText("LblBoQBkdn", level.Label),
                new XElement(ns + "Length", level.Length), new XElement(ns + "Num", level.Numeric ? "Yes" : "No"),
                OptionalText("Alignment", level.Alignment))));
        var boq = new XElement(ns + "BoQ", new XAttribute("ID", document.Id), info, Body(0));
        if (cursor != document.Lines.Length) throw Unavailable();
        var root = new XElement(ns + "GAEB", header, project,
            new XElement(ns + "Award", new XElement(ns + "DP", phase), boq));
        return Utf8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + root.ToString(SaveOptions.DisableFormatting));
    }
}
