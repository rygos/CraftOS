using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace CraftOS.Integrations;

public sealed record IdsPosition(string Article, string Quantity, string Unit, string? NetPrice, string PriceBasis,
    string? Title, string? Notice);
public sealed record IdsBasket(DateOnly Issued, string? Supplier, IdsPosition[] Items);

public static class IdsXml
{
    private static readonly XNamespace Ns = "http://www.itek.de/Shop-Anbindung/Warenkorb/";
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private const int Limit = 131072;

    public static IdsBasket? Read(string? xml)
    {
        if (xml is not { Length: > 0 and <= Limit } || xml.Contains('\ufffd')) return null;
        try
        {
            var order = Load(xml);
            Sequence(order, "WarenkorbInfo", "Order");
            var info = Required(order, "WarenkorbInfo");
            Sequence(info, "Date", "Time", "RueckgabeKZ", "Version");
            if (Value(info, "Version") != "2.5" || Value(info, "RueckgabeKZ") != "Warenkorbrückgabe" ||
                !DateOnly.TryParseExact(Value(info, "Date"), "yyyy-MM-dd", Culture, DateTimeStyles.None, out var date) ||
                !TimeOnly.TryParseExact(Value(info, "Time"), "HH:mm:ss", Culture, DateTimeStyles.None, out _))
                return null;
            var body = Required(order, "Order");
            Sequence(body, "OrderInfo", "SupplierInfo", "CustomerInfo", "DeliveryPlaceInfo", "OrderItem");
            if (body.Element(Ns + "OrderInfo") is { } details)
            {
                Sequence(details, "InquiryNo", "OfferNo", "PartNo", "OrderConfNo", "DeliveryWeek", "DeliveryYear",
                    "DeliveryDate", "ModeOfShipment", "Cur", "ZusatzText", "Kommission");
                if (Value(details, "ModeOfShipment") is not ("Lieferung" or "Abholung")) return null;
                if (Single(details, "Cur") is { } unit && unit != "EUR") return null;
                if (details.Element(Ns + "OrderConfNo") != null) return null;
            }
            var address = body.Element(Ns + "SupplierInfo");
            if (address != null) Sequence(address, "IDNo", "Address");
            var supplier = address == null ? null : Single(address, "IDNo");
            var items = body.Elements(Ns + "OrderItem").ToArray();
            if (items.Length is < 1 or > 100 || supplier is { Length: 0 or > 40 }) return null;
            return new(date, supplier, items.Select(Position).ToArray());
        }
        catch (Exception error) when (error is XmlException or FormatException)
        {
            return null;
        }
    }

    private static XElement Load(string input)
    {
        var settings = new XmlReaderSettings
        {
            XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit,
            MaxCharactersInDocument = Limit, IgnoreComments = true
        };
        using (var probe = XmlReader.Create(new StringReader(input), settings))
        {
            var nodes = 0;
            while (probe.Read())
                if (probe.Depth > 8 || ++nodes > 12000 || probe.AttributeCount > 6 ||
                    probe.NodeType == XmlNodeType.ProcessingInstruction) throw new FormatException();
        }
        using var reader = XmlReader.Create(new StringReader(input), settings);
        var file = XDocument.Load(reader);
        var root = file.Root ?? throw new FormatException();
        if (root.Name != Ns + "Warenkorb" || file.Declaration?.Encoding is { } encoding &&
            !encoding.Equals("utf-8", StringComparison.OrdinalIgnoreCase)) throw new FormatException();
        foreach (var element in root.DescendantsAndSelf())
        {
            if (element.Name.Namespace != Ns ||
                element.Attributes().Any(a => !a.IsNamespaceDeclaration && !(element == root &&
                    a.Name == XName.Get("schemaLocation", "http://www.w3.org/2001/XMLSchema-instance"))) ||
                element.HasElements && element.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
                throw new FormatException();
        }
        return root;
    }

    private static void Sequence(XElement node, params string[] names)
    {
        var previous = -1;
        foreach (var child in node.Elements())
        {
            var name = child.Name.LocalName;
            var index = Array.IndexOf(names, name);
            if (index < 0 || index < previous || index == previous && name != "OrderItem") throw new FormatException();
            previous = index;
        }
    }

    private static XElement Required(XElement node, string key) => node.Element(Ns + key) ?? throw new FormatException();
    private static string Value(XElement node, string key) => Single(node, key) ?? throw new FormatException();

    private static string? Single(XElement node, string key)
    {
        var matches = node.Elements(Ns + key).Take(2).ToArray();
        if (matches.Length == 0) return null;
        if (matches.Length > 1 || matches[0].HasElements) throw new FormatException();
        var value = matches[0].Value.Trim();
        if (value.Length == 0 || value.Any(char.IsControl)) throw new FormatException();
        return value;
    }

    private static string Positive(string value, int digits, int scale)
    {
        if (value.Length > digits + 1 || value.Count(char.IsAsciiDigit) > digits ||
            value.Any(c => !char.IsAsciiDigit(c) && c != '.') || value[0] == '.' || value[^1] == '.' ||
            value.IndexOf('.') is var dot && dot >= 0 && value.Length - dot - 1 > scale ||
            !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, Culture, out var number) || number <= 0m)
            throw new FormatException();
        return number.ToString("0.####", Culture);
    }

    private static IdsPosition Position(XElement row)
    {
        Sequence(row, "ItemChara", "RefItems", "EAN", "ManufacturerID", "ManufacturerIDType", "ArtNo", "Qty",
            "QU", "Kurztext", "Langtext", "OfferPrice", "NetPrice", "PriceBasis", "VAT", "TechnClarification",
            "Hinweis", "Fehlercode", "Fehlertext", "Divers");
        var article = Value(row, "ArtNo");
        var unit = Value(row, "QU");
        var title = Single(row, "Kurztext");
        var hint = Single(row, "Hinweis");
        if (article.Length > 15 || unit.Length > 4 || title?.Length > 100 || hint?.Length > 256 ||
            Single(row, "ItemChara") is not (null or "normal") || Single(row, "TechnClarification") is not (null or "No") ||
            Single(row, "Divers") is not (null or "false" or "0") || row.Element(Ns + "Fehlercode") != null ||
            row.Element(Ns + "Fehlertext") != null) throw new FormatException();
        if (Single(row, "OfferPrice") is { } list) Positive(list, 10, 4);
        var net = Single(row, "NetPrice") is { } price ? Positive(price, 10, 4) : null;
        var basis = Positive(Single(row, "PriceBasis") ?? "1", 10, 2);
        return new(article, Positive(Value(row, "Qty"), 13, 2), unit, net, basis, title, hint);
    }
}
