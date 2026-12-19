using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace CraftOS.Integrations;

public sealed record ExternalPosition(string Article, string Quantity, string Unit, string Price, string Basis,
    string? Title, string? Variant = null);
public sealed record ExternalBasket(DateOnly Issued, ExternalPosition[] Positions);

public static class TradeCarts
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private static readonly Encoding Dos = CodePagesEncodingProvider.Instance.GetEncoding(850)
        ?? throw new NotSupportedException();

    public static ExternalBasket Read(TradeProfile profile, TradeRequest request, TradeResponse reply, DateOnly today)
    {
        if (!TradeAdapters.Matches(profile, request, reply)) throw new InvalidDataException();
        var result = profile.Id switch
        {
            "ugl" => Ugl(request, reply),
            "oci" => Oci(reply, today),
            "opd" => Configuration(reply),
            _ => throw new InvalidDataException()
        };
        if (result.Issued.Year < 1900 || result.Issued > today || result.Positions.Length is < 1 or > 100 ||
            !result.Positions.Any(p => p.Article == request.Article && p.Unit == request.Unit &&
                (profile.Id != "opd" || p.Variant == request.Variant))) throw new InvalidDataException();
        foreach (var row in result.Positions)
            if (!TradeAdapters.Identifier(row.Article, 15) || !TradeAdapters.Identifier(row.Unit, 3) ||
                row.Variant != null && !TradeAdapters.Identifier(row.Variant)) throw new InvalidDataException();
        return result;
    }

    private static string Number(string value, int places)
    {
        if (value.Length is < 1 or > 15 || !char.IsAsciiDigit(value[0]) || !char.IsAsciiDigit(value[^1]) ||
            !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, Culture, out var number) ||
            number <= 0 || decimal.Round(number, places) != number) throw new InvalidDataException();
        return number.ToString("0.####", Culture);
    }

    private static ExternalBasket Ugl(TradeRequest request, TradeResponse reply)
    {
        var bytes = reply.Content;
        if (bytes.Length % 202 != 0 || bytes.Length is < 606 or > 20604) throw new InvalidDataException();
        var count = bytes.Length / 202;
        string Record(int index, string tag)
        {
            var line = Dos.GetString(bytes, index * 202, 202);
            if (line[..3] != tag || line[200..] != "\r\n" || line[..200].Any(char.IsControl))
                throw new InvalidDataException();
            return line[..200];
        }
        var header = Record(0, "KOP");
        if (header[3..13].TrimEnd() != request.Account || header[13..23].TrimEnd() != request.Partner ||
            header[23..25] != "PA" || header[25..40] != request.RequestId.ToString("N")[..15] ||
            header[90..105].TrimEnd() != reply.Reference || header[113..121] != "EUR04.00" ||
            header[121..161].Trim() == "" || !DateOnly.TryParseExact(header[161..169], "yyyyMMdd", Culture,
                DateTimeStyles.None, out var date) || header[169..].Trim() != "") throw new InvalidDataException();
        var ids = new HashSet<string>();
        var rows = new List<ExternalPosition>();
        for (var i = 1; i < count - 1; i++)
        {
            var line = Record(i, "POA");
            if (!line[3..23].All(char.IsAsciiDigit) || !ids.Add(line[13..23]) ||
                !line[38..49].All(char.IsAsciiDigit) || !line[141..152].All(char.IsAsciiDigit) ||
                line[140] is not ('0' or '1' or '2' or '3' or ' ') || line[180] != ' ' ||
                line[181] is not ('H' or ' ') || line[182] is not ('N' or ' ') || line[188..].Trim() != "")
                throw new InvalidDataException();
            var quantity = Number((decimal.Parse(line[38..49], Culture) / 1000).ToString(Culture), 2);
            var total = Number((decimal.Parse(line[141..152], Culture) / 100).ToString(Culture), 2);
            var title = line[49..89].TrimEnd();
            rows.Add(new(line[23..38].TrimEnd(), quantity, line[183..186].TrimEnd(), total, quantity,
                title == "" ? null : title));
        }
        if (Record(count - 1, "END")[163..].Trim() != "") throw new InvalidDataException();
        return new(date, rows.ToArray());
    }

    private static string Decode(string encoded)
    {
        var bytes = new byte[encoded.Length];
        var length = 0;
        for (var i = 0; i < encoded.Length; i++)
        {
            var c = encoded[i];
            if (c is < '!' or > '~') throw new InvalidDataException();
            if (c != '%') bytes[length++] = (byte)(c == '+' ? ' ' : c);
            else
            {
                if (i + 2 >= encoded.Length || !byte.TryParse(encoded.AsSpan(i + 1, 2),
                    NumberStyles.AllowHexSpecifier, Culture, out bytes[length++])) throw new InvalidDataException();
                i += 2;
            }
        }
        return TradeAdapters.Utf8.GetString(bytes, 0, length);
    }

    private static ExternalBasket Oci(TradeResponse reply, DateOnly today)
    {
        if (reply.Content.Length > 131072 || reply.Reference.Length > 35) throw new InvalidDataException();
        var form = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in TradeAdapters.Utf8.GetString(reply.Content).Split('&', 802))
        {
            var pos = pair.IndexOf('=');
            if (pos is < 1 or > 64 || pair.Length > 512 || form.Count >= 800 ||
                !form.TryAdd(Decode(pair[..pos]), Decode(pair[(pos + 1)..]))) throw new InvalidDataException();
        }

        var rows = new List<ExternalPosition>();
        while (form.Count != 0 && rows.Count < 100)
        {
            string Take(string field, int length, string? fallback = null)
            {
                var name = $"NEW_ITEM-{field}[{rows.Count + 1}]";
                if (!form.Remove(name, out var value)) return fallback ?? throw new InvalidDataException();
                if (value.Length > length || string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl))
                    throw new InvalidDataException();
                return value;
            }
            if (Take("EXT_QUOTE_ID", 35) != reply.Reference || Take("CURRENCY", 5) != "EUR")
                throw new InvalidDataException();
            rows.Add(new(Take("VENDORMAT", 15), Number(Take("QUANTITY", 15), 2), Take("UNIT", 3),
                Number(Take("PRICE", 15), 3), Number(Take("PRICEUNIT", 5, "1"), 0), Take("DESCRIPTION", 40)));
        }
        if (form.Count != 0) throw new InvalidDataException();
        return new(today, rows.ToArray());
    }

    private static ExternalBasket Configuration(TradeResponse reply)
    {
        var root = TradeXml.Load(reply.Content, 262144);
        if (root.Name != "PROJECTDATA" || (string?)root.Attribute("version") != "1.1")
            throw new InvalidDataException();
        var head = root.Elements().FirstOrDefault();
        if (head?.Name != "PROJECTHEAD" || root.Nodes().Any(x => x is not XElement))
            throw new InvalidDataException();
        head.Shape("GENERATORINFO", "GENERATION_DATE", "PROJECTINFO", "PARTY");
        head.Field("GENERATORINFO");
        var info = head.Child("PROJECTINFO");
        info.Shape("PROJECTNAME", "PROJECTTYPE", "IDENTIFICATION_NUMBER", "DATE", "CURRENCY");
        var party = head.Child("PARTY");
        party.Shape("NAME1");
        if (info.Field("PROJECTTYPE") != "konfiguration" || info.Field("CURRENCY") != "EUR" ||
            info.Field("IDENTIFICATION_NUMBER", 40) != reply.Reference ||
            (string?)info.Child("IDENTIFICATION_NUMBER").Attribute("type") != "offer" ||
            (string?)info.Child("DATE").Attribute("type") != "document" ||
            (string?)party.Attribute("type") != "supplier" || party.Field("NAME1", 40) != reply.Partner ||
            !DateOnly.TryParseExact(head.Field("GENERATION_DATE"), "yyyy-MM-dd", Culture, DateTimeStyles.None, out var date) ||
            !DateTimeOffset.TryParseExact(info.Field("DATE"), "yyyy-MM-dd'T'HH:mm:ssK", Culture,
                DateTimeStyles.AssumeUniversal, out _)) throw new InvalidDataException();
        info.Field("PROJECTNAME");
        var rows = new List<ExternalPosition>();
        foreach (var item in root.Elements().Skip(1))
        {
            if (item.Name != "POSITION" || rows.Count == 100) throw new InvalidDataException();
            item.Shape("POSITIONNUMBER", "POSITION_CHARA", "PRODUCT");
            if (item.Field("POSITIONNUMBER") != (rows.Count + 1).ToString(Culture) ||
                item.Field("POSITION_CHARA") != "normal") throw new InvalidDataException();
            var product = item.Child("PRODUCT");
            product.Shape("ARTNO", "PRICE", "PRICEBASE", "QU", "QTY", "SYSTEM_REFERENCE");
            var reference = product.Child("SYSTEM_REFERENCE");
            reference.Shape("SYSTEM", "ID");
            if (reference.Field("SYSTEM") != "variant") throw new InvalidDataException();
            rows.Add(new(product.Field("ARTNO", 15), Number(product.Field("QTY"), 2), product.Field("QU", 3),
                Number(product.Field("PRICE"), 4), Number(product.Field("PRICEBASE"), 2), null,
                reference.Field("ID", 48)));
        }
        return new(date, rows.ToArray());
    }
}
