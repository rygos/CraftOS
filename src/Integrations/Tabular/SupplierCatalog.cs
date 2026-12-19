using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CraftOS.Integrations;

public sealed record SupplierCatalog(DatanormSheet Sheet, string Format, string? Origin = null,
    string? Reference = null, DateOnly? Effective = null, string? Partner = null)
{
    public static SupplierCatalog Read(string format, byte[] bytes) => format switch
    {
        "datanorm" => Datanorm(bytes),
        "eldanorm" => Eldanorm(bytes),
        "bmecat" => BmeCat(bytes),
        _ => throw new InvalidDataException()
    };

    private static SupplierCatalog Datanorm(byte[] data)
    {
        var sheet = DatanormFile.Read(data);
        return new(sheet, $"DATANORM {sheet.Version}");
    }

    private static SupplierCatalog Error(string format, int line, string code) =>
        new(new(0, null, null, 0, [], [new(line, code)]), format);

    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private static readonly Encoding Dos = CodePagesEncodingProvider.Instance.GetEncoding(850)
        ?? throw new NotSupportedException();

    private static bool Date(string value, out DateOnly date) =>
        DateOnly.TryParseExact(value, "ddMMyyyy", Culture, DateTimeStyles.None, out date) &&
        date.Year is >= 1900 and <= 9998;

    private static SupplierCatalog Eldanorm(byte[] bytes)
    {
        const string label = "ELDANORM 0196";
        static SupplierCatalog Fail(int line, string code = "elda-pair") => Error(label, line, code);
        if (bytes.Length is 0 or > DatanormFile.MaxBytes) return Fail(0, "size");
        var data = bytes.AsSpan();
        if (data[^1] == 26) data = data[..^1];
        if (data.Length % 130 != 0 || data.Length < 520) return Fail(0, "elda-length");
        var count = data.Length / 130;
        if (count > DatanormFile.MaxArticles * 2 + 2) return Fail(0, "limit");
        if (count % 2 != 0) return Fail(count);
        var lines = new string[count];
        for (var i = 0; i < count; i++)
        {
            var record = data.Slice(i * 130, 130);
            lines[i] = Dos.GetString(record[..128]);
            if (record[128] != 13 || record[129] != 10 || lines[i].Any(char.IsControl))
                return Fail(i + 1, "elda-length");
        }

        var head = lines[0];
        var sender = lines[1];
        if (head[0] != 'V' || !Date(head[1..9], out var issued) || head[9..39].Trim().Length == 0 ||
            head[99..107] != "11000000" || head[107..124].Trim().Length != 0 || head[124..] != "0196")
            return Fail(1, "elda-header");
        if (sender[0] != 'K' || !sender[1..14].All(char.IsAsciiDigit) || sender[14..44].Trim().Length == 0 ||
            !sender[44..57].All(char.IsAsciiDigit) || sender[99..].Trim().Length != 0)
            return Fail(2, "elda-header");
        var rows = new List<DatanormArticle>();
        DateOnly? effective = null;
        for (var i = 2; i < count; i += 2)
        {
            var a = lines[i];
            var b = lines[i + 1];
            var maker = a[16..31].Trim();
            var number = a[31..46].Trim();
            var name = a[46..73].Trim();
            if (!a.StartsWith("A1", StringComparison.Ordinal) || number == "" || name == "") return Fail(i + 1);
            if (a[73..93].Trim() is { Length: > 0 } second) name += " " + second;
            if (b[..2] != "B " || b[2] is not ('2' or '3') || b[3..18].Trim() != (b[2] == '3' ? number : maker) ||
                b[3..18].Trim() == "" || !b[52..57].All(char.IsAsciiDigit) || b[52..57] == "00000" ||
                b[61..67] != "000000" || b[117] != '0') return Fail(i + 2);
            var unit = b[59..61] switch
            {
                "01" => "PCE", "11" => "MMT", "12" => "CMT", "13" => "MTR", "23" => "KGM",
                "33" => "LTR", "43" => "MTK", _ => null
            };
            if (unit == null || b[67] != '3' || b[68] is < '1' or > '4' || b[77..80] != "EUR" ||
                !int.TryParse(b[69..77], NumberStyles.None, Culture, out var cents) || cents == 0 ||
                !Date(b[80..88], out var from) || effective != null && effective != from)
                return Fail(i + 2, "elda-price");
            effective = from;
            var quantity = b[68] switch { '1' => 1, '2' => 10, '3' => 100, _ => 1000 };
            rows.Add(new(i + 1, number, maker == "" ? number : maker, name, unit, false, quantity,
                (cents / 100m).ToString("0.00", Culture), ""));
        }
        return new(new(196, issued, "EUR", 0, rows.ToArray(), []), label, sender[14..44].Trim(),
            head[9..39].Trim(), effective);
    }

    private static SupplierCatalog BmeCat(byte[] bytes)
    {
        const string label = "BMEcat 1.2";
        var line = 1;
        try
        {
            var root = TradeXml.Load(bytes, DatanormFile.MaxBytes);
            if (root.Name.LocalName != "BMECAT" || root.Name.NamespaceName is not
                ("" or "http://www.bmecat.org/XMLSchema/1.2/bmecat_new_catalog") ||
                (string?)root.Attribute("version") != "1.2") return Error(label, line, "bme-header");
            root.Shape("HEADER", "T_NEW_CATALOG");
            var header = root.Child("HEADER");
            header.Shape("GENERATOR_INFO?", "CATALOG", "SUPPLIER");
            var catalog = header.Child("CATALOG");
            catalog.Shape("LANGUAGE", "CATALOG_ID", "CATALOG_VERSION", "CATALOG_NAME?", "CURRENCY?");
            if (catalog.Field("LANGUAGE", 3) is not ("deu" or "ger" or "eng") ||
                catalog.Optional("CURRENCY") is not (null or "EUR")) return Error(label, line, "bme-header");
            var id = catalog.Field("CATALOG_ID", 20);
            var version = catalog.Field("CATALOG_VERSION", 7);
            var digits = version.Split('.');
            if (digits.Length != 2 || digits.Any(v => v.Length is < 1 or > 3 || !v.All(char.IsAsciiDigit)))
                return Error(label, line, "bme-header");
            var source = header.Child("SUPPLIER");
            source.Shape("SUPPLIER_ID?", "SUPPLIER_NAME");
            var origin = source.Field("SUPPLIER_NAME", 50);
            var partner = source.Optional("SUPPLIER_ID", 48);
            if (partner != null && (string?)source.Child("SUPPLIER_ID").Attribute("type") != "buyer_specific")
                return Error(label, line, "bme-header");

            var rows = new List<DatanormArticle>();
            foreach (var row in root.Child("T_NEW_CATALOG").Rows("ARTICLE", DatanormFile.MaxArticles))
            {
                line = ((IXmlLineInfo)row).LineNumber;
                row.Shape("SUPPLIER_AID", "ARTICLE_DETAILS", "ARTICLE_ORDER_DETAILS", "ARTICLE_PRICE_DETAILS");
                if ((string?)row.Attribute("mode") is not (null or "new")) throw new InvalidDataException();
                var number = row.Field("SUPPLIER_AID", 32);
                var details = row.Child("ARTICLE_DETAILS");
                details.Shape("DESCRIPTION_SHORT", "DESCRIPTION_LONG?", "EAN?", "MANUFACTURER_AID?", "MANUFACTURER_NAME?");
                var order = row.Child("ARTICLE_ORDER_DETAILS");
                order.Shape("ORDER_UNIT", "PRICE_QUANTITY?");
                var unit = order.Field("ORDER_UNIT", 3);
                var terms = row.Child("ARTICLE_PRICE_DETAILS");
                terms.Shape("ARTICLE_PRICE");
                var price = terms.Child("ARTICLE_PRICE");
                price.Shape("PRICE_AMOUNT", "PRICE_CURRENCY?", "TAX?");
                var amount = price.Field("PRICE_AMOUNT", 16);
                if (unit is not ("C62" or "MTR" or "MMT" or "CMT" or "KGM" or "LTR" or "MTK") ||
                    !int.TryParse(order.Optional("PRICE_QUANTITY") ?? "1", NumberStyles.None, Culture, out var quantity) ||
                    quantity is < 1 or > 1000000 || (string?)price.Attribute("price_type") != "net_customer" ||
                    (price.Optional("PRICE_CURRENCY") ?? catalog.Optional("CURRENCY")) != "EUR" ||
                    !decimal.TryParse(amount, NumberStyles.AllowDecimalPoint, Culture, out var value) || value <= 0 ||
                    decimal.Round(value, 4) != value) return Error(label, line, "bme-price");
                rows.Add(new(line, number, details.Optional("MANUFACTURER_AID", 50) ?? number,
                    details.Field("DESCRIPTION_SHORT", 80), unit, false, quantity, amount, ""));
            }
            return new(new(12, null, "EUR", 0, rows.ToArray(), []), label, origin, id + " · " + version, Partner: partner);
        }
        catch (XmlException ex) { return Error(label, ex.LineNumber, "bme-xml"); }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
        {
            return Error(label, line, "bme-xml");
        }
    }
}
