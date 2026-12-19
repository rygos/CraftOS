using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace CraftOS.Integrations;

public sealed record DirectoryCompany(string Server, string Id, string Name, string? Street, string? PostalCode,
    string? City, string? Country);
public sealed record ProductPart(int Position, string Number, string Description, int Quantity);
public sealed record ProductInfo(string SupplierPid, string ManufacturerPid, string Description, string? DataSheet,
    string? Drawing, ProductPart[] Parts);

public static class TradeDocuments
{
    public static DirectoryCompany Company(TradeResponse reply)
    {
        XNamespace soap = "http://schemas.xmlsoap.org/soap/envelope/";
        var root = TradeXml.Load(reply.Content, 65536);
        if (root.Name != soap + "Envelope") throw new InvalidDataException();
        root.Shape("Body");
        var body = root.Child("Body");
        var answer = body.Elements().FirstOrDefault();
        if (answer == null || answer.Name.LocalName != "GetAllgemeineAuskunftAntwort" ||
            body.Elements().Skip(1).Any()) throw new InvalidDataException();
        answer.Shape("Schnittstellenversion", "Serverkennung", "Status", "Unternehmen");
        var state = answer.Child("Status");
        state.Shape("Code", "Meldung?");
        var company = answer.Child("Unternehmen");
        company.Shape("ID", "Name", "Strasse?", "PLZ?", "Ort?", "Land?", "Kundennummer_erforderlich?",
            "Benutzername_erforderlich?", "Password_erforderlich?");
        var id = company.Field("ID", 18);
        if (answer.Field("Schnittstellenversion") != "2.0" || state.Field("Code") is not ("0" or "10") ||
            !id.All(char.IsAsciiDigit) || id != reply.Partner || id != reply.Reference)
            throw new InvalidDataException();
        return new(answer.Field("Serverkennung", 40), id, company.Field("Name", 256), company.Optional("Strasse", 256),
            company.Optional("PLZ", 15), company.Optional("Ort", 256), company.Optional("Land", 256));
    }

    private sealed record Basic(string ProductShortDescr);
    private sealed record Attachment(string Type, string Filename, string MediaType, byte[] Content);
    private sealed record Master(string SupplierPid, string ManufacturerPid, Basic Basic,
        Attachment[]? Documents = null, ProductPart[]? Sparepartlists = null);

    private static bool Label(string? value, int limit) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= limit && !value.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format);

    public static ProductInfo Product(TradeRequest request, TradeResponse reply)
    {
        var master = JsonSerializer.Deserialize<Master>(reply.Content, TradeAdapters.Wire);
        if (master == null || master.SupplierPid != request.Article || master.ManufacturerPid != request.MakerNumber ||
            reply.Reference != request.Article || !Label(master.Basic.ProductShortDescr, 160))
            throw new InvalidDataException();
        var parts = master.Sparepartlists ?? [];
        if (parts.Length > 100 || parts.Any(p => p == null || p.Position is < 1 or > 999 ||
                p.Quantity is < 1 or > 9999 || !TradeAdapters.Identifier(p.Number) || !Label(p.Description, 160)) ||
            parts.DistinctBy(p => p.Position).Count() != parts.Length) throw new InvalidDataException();
        string? text = null;
        string? drawing = null;
        foreach (var file in master.Documents ?? [])
        {
            if (file == null || !TradeAdapters.Identifier(file.Filename, 80) || file.Filename.Contains('/') ||
                file.Content.Length is 0 or > 65536) throw new InvalidDataException();
            switch (file.Type)
            {
                case "DB" when text == null && file.MediaType == "text/plain" &&
                    file.Filename.EndsWith(".txt", StringComparison.OrdinalIgnoreCase):
                    text = TradeAdapters.Utf8.GetString(file.Content);
                    if (string.IsNullOrWhiteSpace(text) || text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
                        throw new InvalidDataException();
                    break;
                case "TZ" when drawing == null && file.MediaType == "image/svg+xml" &&
                    file.Filename.EndsWith(".svg", StringComparison.OrdinalIgnoreCase):
                    drawing = Diagram(file.Content);
                    break;
                default: throw new InvalidDataException();
            }
        }
        return new(master.SupplierPid, master.ManufacturerPid, master.Basic.ProductShortDescr, text, drawing, parts);
    }

    private static string Diagram(byte[] data)
    {
        XNamespace svg = "http://www.w3.org/2000/svg";
        var root = TradeXml.Load(data, 65536);
        const string frame = "0 0 640 220";
        if (root.Name != svg + "svg" || (string?)root.Attribute("viewBox") != frame ||
            root.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name != "viewBox") ||
            root.Nodes().Any(x => x is not XElement) || root.Elements().Count() is 0 or > 256)
            throw new InvalidDataException();
        var result = new XElement(svg + "svg", new XAttribute("viewBox", frame));
        foreach (var shape in root.Elements())
        {
            if (shape.Name.Namespace != svg || shape.HasElements || shape.Name.LocalName is not
                ("line" or "circle" or "rect" or "path" or "text") ||
                (shape.Name.LocalName == "text" ? !Label(shape.Value, 60) : shape.Value.Length != 0))
                throw new InvalidDataException();
            var clean = new XElement(shape.Name, shape.Value);
            foreach (var attr in shape.Attributes())
            {
                var value = attr.Value;
                var valid = attr.Name.LocalName switch
                {
                    "stroke" or "fill" => value == "none" || value.Length == 7 && value[0] == '#' &&
                        value.Skip(1).All(char.IsAsciiHexDigit),
                    "d" => shape.Name.LocalName == "path" && value.Length is > 0 and <= 1024 &&
                        value.All(c => char.IsAsciiDigit(c) || "MLHVQCAZmlhvqcaz ,.-".Contains(c)),
                    "x" or "y" or "x1" or "y1" or "x2" or "y2" or "cx" or "cy" or "r" or "width" or "height"
                        or "rx" or "stroke-width" or "font-size" => int.TryParse(value, NumberStyles.None,
                            CultureInfo.InvariantCulture, out var n) && n <= 1024,
                    _ => false
                };
                if (!valid || attr.Name.Namespace != XNamespace.None) throw new InvalidDataException();
                clean.Add(new XAttribute(attr.Name, value));
            }
            result.Add(clean);
        }
        return Convert.ToBase64String(TradeAdapters.Utf8.GetBytes(result.ToString(SaveOptions.DisableFormatting)));
    }
}
