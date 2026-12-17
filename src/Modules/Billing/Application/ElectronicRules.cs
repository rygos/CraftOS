using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using static CraftOS.Billing.InvoiceRules;

namespace CraftOS.Billing;

// A narrow import profile. Only explicitly consumed fields may enter the readable projection.
public static partial class ElectronicRules
{
    public const string Hybrid = "zugferd-2.5.2-en16931";
    public const string Ubl = "xrechnung-3.0.2-ubl";
    public const string Version = "craftos-de-1";
    private const int MaxSize = 524288;
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private sealed class Rejected(string code) : Exception
    {
        public string Code => code;
    }

    private static void Require(bool condition, string code = "required")
    {
        if (!condition) throw new Rejected(code);
    }

    private static XElement Read(byte[] data)
    {
        Require(data.Length is >= 8 and <= MaxSize, "syntax");
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxSize,
            MaxCharactersFromEntities = 1024
        };
        // Bound depth, elements and attributes before materialising a tree.
        using var buffer = new MemoryStream(data, writable: false);
        using (var scanner = XmlReader.Create(buffer, settings))
        {
            var count = 0;
            while (scanner.Read())
            {
                Require(scanner.NodeType is XmlNodeType.XmlDeclaration or XmlNodeType.Element or XmlNodeType.Text
                    or XmlNodeType.EndElement or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace, "syntax");
                Require(scanner.Depth <= 16 && scanner.AttributeCount <= 16 && ++count <= 40000, "syntax");
            }
        }
        buffer.Position = 0;
        using var reader = XmlReader.Create(buffer, settings);
        return XDocument.Load(reader).Root ?? throw new Rejected("syntax");
    }

    private sealed class Fields
    {
        private readonly XElement[] children;
        private int index;
        private readonly XNamespace scalar;
        private readonly XNamespace group;
        private readonly List<Fields> all;

        internal Fields(XElement node, XNamespace fieldNamespace, XNamespace groupNamespace, List<Fields> sections)
        {
            Require(node.Attributes().All(a => a.IsNamespaceDeclaration) &&
                node.Nodes().OfType<XText>().All(t => string.IsNullOrWhiteSpace(t.Value)), "structure");
            children = node.Elements().ToArray();
            scalar = fieldNamespace;
            group = groupNamespace;
            all = sections;
            all.Add(this);
        }

        internal bool Done => index == children.Length;
        internal bool Has(string field) => Next(scalar + field);
        private bool Next(XName name) => !Done && children[index].Name == name;

        private XElement Take(XName name) => Next(name) ? children[index++] : throw new Rejected("required");
        internal Fields Group(string name, XNamespace? ns = null) =>
            new(Take((ns ?? group) + name), scalar, group, all);
        internal Fields? Maybe(string name) => Next(group + name) ? Group(name) : null;

        internal IEnumerable<Fields> Many(string name, int maximum)
        {
            var n = 0;
            while (Next(group + name))
            {
                Require(++n <= maximum, "structure");
                yield return Group(name);
            }
        }

        internal string? Optional(string name, int limit = 200) =>
            Next(scalar + name) ? Field(name, limit) : null;

        internal string Field(string name, int limit = 200, string? attribute = null, string? expected = null,
            XNamespace? ns = null, bool paymentTerms = false)
        {
            var item = Take((ns ?? scalar) + name);
            Require(!item.HasElements && item.Attributes().Where(a => !a.IsNamespaceDeclaration)
                .All(a => attribute != null && a.Name == attribute && a.Value == expected), "structure");
            if (attribute != null) Require(item.Attribute(attribute)?.Value == expected);
            // The DE-R-018 discount line ends in LF. Other fields still reject control characters.
            var value = item.Value;
            if (paymentTerms && value.StartsWith("#SKONTO#", StringComparison.Ordinal) && value.EndsWith('\n'))
                value = value[..^1];
            var text = Text(value, limit);
            Require(!text.Any(c => c is >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069'), "structure");
            return text;
        }

        internal void Expect(string name, string expected, string code = "required") =>
            Require(Field(name, 256) == expected, code);

        internal string Amount(string name, bool currency = false, int scale = 2)
        {
            var value = currency ? Field(name, 28, "currencyID", "EUR") : Field(name, 28);
            var number = Numeric(value, scale);
            return scale == 2 ? Money(number) : value;
        }

        internal (string Value, string Unit) Quantity(string name)
        {
            if (!Next(scalar + name)) throw new Rejected("required");
            var unit = children[index].Attribute("unitCode")?.Value;
            Require(unit is "C62" or "HUR" or "MIN" or "DAY" or "MON" or "MTR" or "MTK" or "MTQ"
                or "KMT" or "KGM" or "TNE" or "LTR" or "LS" or "SET");
            var quantity = Field(name, 28, "unitCode", unit);
            Require(Numeric(quantity, 6) > 0, "amount");
            return (quantity, unit!);
        }
    }

    private static DateOnly Date(string text, string format = "yyyy-MM-dd") =>
        DateOnly.TryParseExact(text, format, Culture, DateTimeStyles.None, out var date) && date.Year is >= 2000 and <= 2200
            ? date : throw new Rejected("required");

    private static decimal Numeric(string text, int scale)
    {
        var dot = text.IndexOf('.');
        if (!char.IsAsciiDigit(text[0]) || text[^1] == '.' || dot >= 0 && text.Length - dot > scale + 1 ||
            !decimal.TryParse(text, NumberStyles.AllowDecimalPoint, Culture, out var value) || value > 99999999999999999m)
            throw new Rejected("amount");
        return value;
    }

    private static string VatId(string value)
    {
        Require(value.Length == 11 && value.StartsWith("DE", StringComparison.Ordinal) && value[2..].All(char.IsAsciiDigit));
        return value;
    }

    public static InvoiceInspection Inspect(string format, byte[]? xml, string companyName)
    {
        if (xml == null) return new(null, "rejected", "container", null);
        string? profile = null;
        try
        {
            var root = Read(xml);
            var sections = new List<Fields>();
            ReceivedInvoice invoice;
            if (format == "ubl" && root.Name == UblInvoice.Invoice + "Invoice")
            {
                invoice = ParseUbl(new Fields(root, UblInvoice.Cbc, UblInvoice.Cac, sections));
                profile = Ubl;
            }
            else if (format == "zugferd" && root.Name == CiiInvoice.Rsm + "CrossIndustryInvoice")
            {
                invoice = ParseCii(new Fields(root, CiiInvoice.Ram, CiiInvoice.Ram, sections));
                profile = Hybrid;
            }
            else throw new Rejected("profile");
            Require(sections.All(section => section.Done), "structure");
            Check(invoice);
            Require(string.Equals(companyName.Trim(), invoice.Buyer.Name, StringComparison.OrdinalIgnoreCase), "receiver");
            return new(profile, "checked", "complete", invoice);
        }
        catch (Rejected e) { return new(profile, "rejected", e.Code, null); }
        catch (XmlException) { return new(null, "rejected", "syntax", null); }
        catch (OverflowException) { return new(profile, "rejected", "amount", null); }
        catch (ModuleException e) when (e.Failure == Failure.Invalid)
        {
            return new(profile, "rejected", "required", null);
        }
    }

    private static void Check(ReceivedInvoice invoice)
    {
        Require(invoice.Type is "380" or "326" && invoice.IssuedOn <= invoice.DueOn &&
            invoice.Phone.Count(char.IsAsciiDigit) >= 6 && invoice.Lines.Length > 0 && invoice.Groups.Length > 0);
        Require(invoice.Lines.DistinctBy(l => l.Id).Count() == invoice.Lines.Length &&
            invoice.Previous.DistinctBy(x => x.Number).Count() == invoice.Previous.Length &&
            invoice.Previous.All(x => x.Number != invoice.Number && x.IssuedOn <= invoice.IssuedOn), "structure");
        var grouped = invoice.Lines.GroupBy(l => (l.Category, Rate: Value(l.Rate)))
            .ToDictionary(g => g.Key, g => g.Sum(l => Value(l.Net)));
        Require(grouped.Count == invoice.Groups.Length, "amount");
        foreach (var group in invoice.Groups)
        {
            var rate = Value(group.Rate);
            Require(group.Category switch
            {
                "S" => rate is 7 or 19 && group.LegalText == null,
                "AE" => rate == 0 && group.LegalText != null && invoice.Buyer.VatId != null &&
                    invoice.Buyer.VatId != invoice.Seller.VatId,
                "E" => rate == 0 && group.LegalText != null,
                _ => false
            }, "tax");
            Require(grouped.Remove((group.Category, rate), out var basis) && Value(group.Net) == basis &&
                decimal.Round(basis * rate / 100, 2, MidpointRounding.AwayFromZero) == Value(group.Tax), "amount");
        }
        var net = invoice.Lines.Sum(l => Value(l.Net));
        var tax = invoice.Groups.Sum(g => Value(g.Tax));
        Require(net > 0 && net == Value(invoice.Net) && tax == Value(invoice.Tax) && net + tax == Value(invoice.Gross)
            && net + tax - Value(invoice.Prepaid) == Value(invoice.Payable), "amount");
    }

    private static ReceivedLine Position(string id, string name, (string Value, string Unit) quantity,
        (string Value, string Unit) basis, string price, string net, string category, string rate)
    {
        Require(quantity.Unit == basis.Unit && Value(net) > 0 &&
            decimal.Round(Value(price) * Value(quantity.Value) / Value(basis.Value), 2, MidpointRounding.AwayFromZero)
                == Value(net), "amount");
        return new(id, name, quantity.Value, quantity.Unit, basis.Value, price, net, category, rate);
    }
}
