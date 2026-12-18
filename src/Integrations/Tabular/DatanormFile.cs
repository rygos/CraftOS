using System.Globalization;
using System.Text;

namespace CraftOS.Integrations;

public sealed record DatanormIssue(int Line, string Code);
public sealed record DatanormArticle(int Line, string Number, string MakerNumber, string Name, string Unit,
    bool ListPrice, int Quantity, string Amount, string DiscountGroup);
public sealed record DatanormSheet(int Version, DateOnly? Issued, string? Currency, int Supplementary,
    DatanormArticle[] Articles, DatanormIssue[] Issues);

public static class DatanormFile
{
    public const int MaxBytes = 4 * 1024 * 1024;
    public const int MaxArticles = 3000;
    private const int MaxLines = 65000;
    private static readonly Encoding Dos = CodePagesEncodingProvider.Instance.GetEncoding(850)
        ?? throw new NotSupportedException();

    public static DatanormSheet Read(byte[] data)
    {
        static DatanormSheet Error(int line, string code) => new(0, null, null, 0, [], [new(line, code)]);
        if (data.Length is 0 or > MaxBytes) return Error(0, "size");
        var source = data.AsSpan();
        if (source[^1] == 0x1a) source = source[..^1];
        if (source.Count((byte)'\n') > MaxLines) return Error(0, "limit");
        var lines = Dos.GetString(source).Split('\n');
        var count = lines.Length;
        if (lines[^1].Length == 0) count--;
        if (count < 1) return Error(1, "header");
        if (count > MaxLines) return Error(0, "limit");
        string Line(int index) => lines[index].EndsWith('\r') ? lines[index][..^1] : lines[index];

        var header = Line(0);
        if (header.Length > 512 || header.Any(char.IsControl)) return Error(1, "length");
        var problem = Header(header, out var version, out var date, out var currency);
        if (problem != null) return Error(1, problem);

        var articles = new List<DatanormArticle>();
        var issues = new List<DatanormIssue>();
        var numbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var supplementary = 0;
        var ended = false;
        for (var index = 1; index < count; index++)
        {
            var line = index + 1;
            var raw = Line(index);
            if (raw.Length is < 3 or > 512 || raw[^1] != ';')
            {
                issues.Add(new(line, "length"));
                continue;
            }
            if (raw.Any(char.IsControl) && !SupplementaryText(raw, version))
            {
                issues.Add(new(line, "character"));
                continue;
            }
            var fields = raw.Split(';', StringSplitOptions.TrimEntries);
            switch (fields[0])
            {
                case "A":
                    if (articles.Count == MaxArticles) return Error(line, "limit");
                    var failure = Article(version, fields, line, out var article);
                    if (failure != null) issues.Add(new(line, failure));
                    else if (!numbers.Add(article!.Number)) issues.Add(new(line, "ambiguous"));
                    else articles.Add(article);
                    break;
                case "B" when version == 4:
                case "T":
                    var size = fields[0] == "B" ? 17 : version == 4 ? 11 : 7;
                    if (fields.Length != size || fields[2].Length == 0) issues.Add(new(line, "length"));
                    else if (fields[1] != "N") issues.Add(new(line, "action"));
                    else supplementary++;
                    break;
                case "E" when version == 5:
                    if (line != count || fields.Length is < 3 or > 4 || !Digits(fields[1], 6) ||
                        int.Parse(fields[1], CultureInfo.InvariantCulture) != count)
                        issues.Add(new(line, "end"));
                    ended = true;
                    break;
                default:
                    issues.Add(new(line, "record"));
                    break;
            }
        }
        if (version == 5 && !ended) issues.Add(new(count + 1, "end"));
        if (articles.Count == 0 && issues.Count == 0) issues.Add(new(0, "empty"));
        return new(version, date, currency, supplementary, issues.Count == 0 ? articles.ToArray() : [], issues.ToArray());
    }

    private static bool SupplementaryText(string raw, int version)
    {
        if (!raw.StartsWith("T;", StringComparison.Ordinal)) return false;
        var field = 1;
        foreach (var c in raw)
        {
            if (c == ';') field++;
            else if (char.IsControl(c) && (c is not ('\t' or '\u001f') ||
                (version == 4 ? field is not (7 or 10) : field != 6))) return false;
        }
        return true;
    }

    private static string? Header(string header, out int version, out DateOnly date, out string currency)
    {
        (version, date, currency) = (0, default, "");
        string stamp;
        if (header.StartsWith("V;", StringComparison.Ordinal))
        {
            var fields = header.Split(';');
            if (fields[1] != "050") return "version";
            if (fields.Length is < 6 or > 16 || fields[^1] != "" || fields[2] != "A") return "header";
            version = 5;
            stamp = fields[3];
            currency = fields[4];
        }
        else
        {
            if (!header.StartsWith("V ", StringComparison.Ordinal)) return "header";
            if (header.Length != 128) return "length";
            if (header[123..125] != "04") return "version";
            version = 4;
            stamp = (header[6] < '5' ? "20" : "19") + header[6..8] + header[4..6] + header[2..4];
            currency = header[125..];
        }
        if (!DateOnly.TryParseExact(stamp, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return "date";
        return currency is "EUR" or "CHF" or "USD" or "GBP" ? null : "currency";
    }

    private static bool Digits(string field, int max) =>
        field.Length > 0 && field.Length <= max && field.All(char.IsAsciiDigit);

    private static string? Article(int version, string[] fields, int line, out DatanormArticle? article)
    {
        article = null;
        var old = version == 4;
        if (old ? fields.Length != 14 : fields.Length is < 10 or > 30) return "length";
        if (fields[1] != "N") return "action";
        var first = fields[old ? 4 : 3];
        var second = fields[old ? 5 : 4];
        var maker = !old && fields.Length > 16 ? fields[16] : "";
        var unit = fields[old ? 8 : 5];
        var price = fields[old ? 9 : 8];
        var discount = fields[old ? 10 : 9];
        if (fields[2].Length is 0 or > 15 || maker.Length > 35) return "number";
        if (first.Length is 0 or > 40 || second.Length > 40 || old && fields[3].Length > 2) return "text";
        if (unit.Length is 0 or > 4) return "unit";
        if (fields[6] is not ("1" or "2")) return "price-type";
        if (discount.Length > 4) return "discount-group";
        var quantity = old
            ? fields[7] switch { "0" => 1, "1" => 10, "2" => 100, "3" => 1000, _ => 0 }
            : Digits(fields[7], 6) ? int.Parse(fields[7], CultureInfo.InvariantCulture) : 0;
        if (quantity == 0) return "quantity";
        if (!Digits(price, old ? 8 : 10)) return "price";
        var amount = decimal.Parse(price, CultureInfo.InvariantCulture) / 100m;
        if (amount <= 0m) return "price";
        article = new(line, fields[2], maker.Length == 0 ? fields[2] : maker,
            second.Length == 0 ? first : first + " " + second, unit, fields[6] == "1", quantity,
            amount.ToString("0.00", CultureInfo.InvariantCulture), discount);
        return null;
    }
}
