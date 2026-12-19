using System.Globalization;

namespace CraftOS.Integrations;

public sealed record OrderItem(string Number, string Quantity, string Unit, string Net, DateOnly NeededBy);
public sealed record OrderAnswer(string Reference, string Order, string Decision);

public static class Edifact
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private static bool Id(string value) => TradeAdapters.Identifier(value, 35);

    private static string Wrap(string sender, string recipient, string control, DateTime now, List<string> segments)
    {
        if (!Id(sender) || !Id(recipient) || !TradeAdapters.Identifier(control, 14))
            throw new InvalidDataException();
        segments.Add($"UNT+{segments.Count + 1}+{control}");
        return "UNB+UNOC:3+" + sender + ":ZZ+" + recipient + ":ZZ+" + now.ToString("yyMMdd:HHmm", Culture) +
            "+" + control + "'" + string.Join("'", segments) + "'UNZ+1+" + control + "'";
    }

    public static string Order(string buyer, string supplier, string reference, DateOnly date, DateTime now,
        OrderItem[] items)
    {
        if (!Id(reference) || items.Length is 0 or > 100) throw new InvalidDataException();
        var control = reference[^Math.Min(14, reference.Length)..];
        var segments = new List<string>
        {
            $"UNH+{control}+ORDERS:D:01B:UN", $"BGM+220+{reference}+9", "DTM+137:" + date.ToString("yyyyMMdd", Culture) + ":102",
            $"NAD+BY+{buyer}::92", $"NAD+SU+{supplier}::92", "CUX+2:EUR:9"
        };
        for (var index = 0; index < items.Length; index++)
        {
            var item = items[index];
            if (!Id(item.Number) || !TradeAdapters.Identifier(item.Unit, 3) ||
                !Amount(item.Quantity, 6, 15) || !Amount(item.Net, 2, 18)) throw new InvalidDataException();
            segments.Add($"LIN+{index + 1}++{item.Number}:SA");
            segments.Add($"QTY+21:{item.Quantity}:{item.Unit}");
            segments.Add("DTM+2:" + item.NeededBy.ToString("yyyyMMdd", Culture) + ":102");
            segments.Add("MOA+203:" + item.Net);
        }
        segments.Add("UNS+S");
        segments.Add($"CNT+2:{items.Length}");
        return Wrap(buyer, supplier, control, now, segments);
    }

    private static bool Amount(string value, int places, int length) =>
        value.Length <= length && decimal.TryParse(value, NumberStyles.AllowDecimalPoint, Culture, out var number) &&
        number > 0 && decimal.Round(number, places) == number;

    public static string ExampleReply(string buyer, string supplier, string number, string order,
        DateTime now, bool decline)
    {
        if (!Id(order) || !Id(number)) throw new InvalidDataException();
        var control = number[^Math.Min(14, number.Length)..];
        return Wrap(supplier, buyer, control, now,
        [
            $"UNH+{control}+ORDRSP:D:01B:UN", $"BGM+231+{number}+" + (decline ? "27" : "29"),
            "DTM+137:" + now.ToString("yyyyMMdd", Culture) + ":102", $"RFF+ON:{order}",
            $"NAD+BY+{buyer}::92", $"NAD+SU+{supplier}::92", "UNS+S"
        ]);
    }

    public static OrderAnswer Answer(TradeResponse reply)
    {
        if (reply.Content.Length > 8192 || !Id(reply.Reference)) throw new InvalidDataException();
        var parts = TradeAdapters.Utf8.GetString(reply.Content).Split('\'', 12);
        if (parts.Length != 11 || parts[^1] != "") throw new InvalidDataException();
        var header = parts[0].Split('+');
        var message = parts[2].Split('+');
        var date = parts[3].Split(':');
        var source = parts[4].Split(':');
        if (header.Length != 6 || header[0] != "UNB" || header[1] != "UNOC:3" ||
            header[2] != reply.Partner + ":ZZ" || header[3] != reply.Account + ":ZZ" ||
            !DateTime.TryParseExact(header[4], "yyMMdd:HHmm", Culture, DateTimeStyles.None, out _) ||
            !TradeAdapters.Identifier(header[5], 14) || parts[1] != $"UNH+{header[5]}+ORDRSP:D:01B:UN" ||
            message.Length != 4 || message[0] != "BGM" || message[1] != "231" || message[2] != reply.Reference ||
            message[3] is not ("27" or "29") || date.Length != 3 || date[0] != "DTM+137" || date[2] != "102" ||
            !DateOnly.TryParseExact(date[1], "yyyyMMdd", Culture, DateTimeStyles.None, out _) ||
            source.Length != 2 || source[0] != "RFF+ON" || !Id(source[1]) ||
            parts[5] != $"NAD+BY+{reply.Account}::92" || parts[6] != $"NAD+SU+{reply.Partner}::92" ||
            parts[7] != "UNS+S" || parts[8] != "UNT+8+" + header[5] || parts[9] != "UNZ+1+" + header[5])
            throw new InvalidDataException();
        return new(message[2], source[1], message[3] == "29" ? "confirmed" : "declined");
    }
}
