using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing;

public static class InvoiceRules
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    public const string Zone = "Europe/Berlin";
    public static DateOnly Day(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById(Zone)));

    public static string Digest<T>(T content) => Hash(JsonSerializer.SerializeToUtf8Bytes(content));
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    public static string Text(string? value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(char.IsControl)) throw Invalid();
        try { return XmlConvert.VerifyXmlChars(value.Trim()); }
        catch (XmlException) { throw Invalid(); }
    }

    public static string? Optional(string? value, int limit) =>
        string.IsNullOrWhiteSpace(value) ? null : Text(value, limit);

    public static decimal Value(string value) =>
        decimal.TryParse(value, NumberStyles.AllowDecimalPoint, Culture, out var result) ? result : throw Invalid();

    public static string Money(decimal value) => value.ToString("F2", Culture);
    public static InvoiceTotals Totals(string amount, int basisPoints)
    {
        var net = Value(amount);
        if (net is <= 0 or > 9999999999999999m || decimal.Round(net, 2) != net ||
            basisPoints is not (700 or 1900)) throw Invalid();
        var tax = decimal.Round(net * basisPoints / 10000m, 2, MidpointRounding.AwayFromZero);
        return new(Money(net), Money(tax), Money(net + tax), Money(net + tax), (basisPoints / 100m).ToString(Culture));
    }

    public static string UnitCode(string unit) => Text(unit, 16).ToLowerInvariant().TrimEnd('.') switch
    {
        "stk" or "st" or "stück" or "stueck" or "pcs" or "stückzahl" or "einheit" => "C62",
        "std" or "stunde" or "stunden" or "h" => "HUR",
        "min" or "minute" => "MIN",
        "tag" or "tage" => "DAY",
        "monat" or "monate" => "MON",
        "m" or "lfm" or "meter" => "MTR",
        "m²" or "m2" or "qm" => "MTK",
        "m³" or "m3" or "cbm" => "MTQ",
        "km" => "KMT",
        "kg" => "KGM",
        "t" => "TNE",
        "l" or "liter" => "LTR",
        "pau" or "psch" or "pauschal" or "pauschale" or "pausch" => "LS",
        "satz" or "set" => "SET",
        _ => throw Invalid()
    };

    internal static string Email(string? value)
    {
        var address = Text(value, 254);
        if (!MailAddress.TryCreate(address, out var parsed) || parsed.Address != address ||
            !parsed.Host.Contains('.') || parsed.Host.EndsWith('.')) throw Invalid();
        return address;
    }

    public static BillAddress Address(string? street, string? postalCode, string? city, string country)
    {
        var postal = Text(postalCode, 5);
        if (country != "DE" || postal.Length != 5 || !postal.All(char.IsAsciiDigit)) throw Invalid();
        return new(Text(street, 160), postal, Text(city, 100), country);
    }

    private static int Mod97(string input)
    {
        var rest = 0;
        foreach (var c in input)
            rest = char.IsAsciiDigit(c) ? (rest * 10 + c - '0') % 97 :
                c is >= 'A' and <= 'Z' ? (rest * 100 + c - 'A' + 10) % 97 : throw Invalid();
        return rest;
    }

    public static string LeitwegId(string value)
    {
        var code = Text(value, 46).ToUpperInvariant();
        var parts = code.Split('-');
        if (parts.Length is < 2 or > 3 || parts[0].Length is < 2 or > 12 || !parts[0].All(char.IsAsciiDigit) ||
            parts.Length == 3 && parts[1].Length is < 1 or > 30 ||
            parts[^1] != (98 - Mod97(string.Concat(parts[..^1]) + "00")).ToString("D2", Culture)) throw Invalid();
        return code;
    }

    public static string Iban(string? input)
    {
        var number = Text(input, 32).Replace(" ", "").ToUpperInvariant();
        if (number.Length != 22 || !number.StartsWith("DE", StringComparison.Ordinal) ||
            !number[2..].All(char.IsAsciiDigit) || Mod97(number[4..] + number[..4]) != 1) throw Invalid();
        return number;
    }

    public static InvoiceRule Rule(ModuleCompany company, SetInvoiceRule input, Guid actor, DateTime at)
    {
        if (!input.Confirmed || input.Revision < 0 || input.Effective.Year is < 2000 or > 2199 ||
            input.PaymentDays is < 1 or > 365) throw Invalid();
        var policy = InvoiceTax.Policy(input);
        var vatId = Text(input.VatId, 11).ToUpperInvariant();
        var phone = Text(input.Phone, 48);
        if (vatId.Length != 11 || !vatId.StartsWith("DE", StringComparison.Ordinal) ||
            !vatId[2..].All(char.IsAsciiDigit) || phone.Count(char.IsAsciiDigit) < 6 ||
            phone.Any(c => !char.IsAsciiDigit(c) && !" +-()/".Contains(c))) throw Invalid();
        var seller = new InvoiceSeller(Text(company.Name, 200),
            Address(input.Street, input.PostalCode, input.City, "DE"), vatId, Text(input.Contact, 100), phone,
            Email(input.Email), Iban(input.Iban));
        return new(input.Revision + 1, input.Effective, Text(input.Version, 60), seller, input.TaxBasisPoints,
            input.PaymentDays, input.ApprovalRequired, input.AutoDispatch, Text(input.Evidence, 300), actor, at, policy);
    }

    public static InvoiceRoute Route(BillParty party, SetInvoiceRecipient input, Guid actor, DateTime at)
    {
        if (!input.Confirmed || input.Revision < 0) throw Invalid();
        if (input.CustomerRevision != party.CustomerRevision || input.RecipientId != party.RecipientId ||
            input.RecipientRevision != party.RecipientRevision || input.AddressId != party.AddressId) throw Conflict();
        var channel = (party.Kind, input.Kind) switch
        {
            ("private", "b2c") => "test-pdf",
            ("business", "b2b") => "test-ubl",
            ("business", "b2g") => "test-bund",
            _ => throw Invalid()
        };
        var reference = input.Kind == "b2g" ? LeitwegId(input.BuyerReference!) :
            input.Kind == "b2b" ? Text(input.BuyerReference, 100) : party.Number;
        return new(input.Revision + 1, party, input.Kind!, Email(input.Email), reference,
            Optional(input.VendorNumber, 100), channel,
            Text(input.Evidence, 300), actor, at);
    }

    public static InvoiceTerms Terms(InvoiceInput source, InvoiceRule rule, InvoiceDraft draft)
    {
        var order = source.Order;
        if (!source.Recipient.Current || source.Recipient.Route is not { } route || route.Party != source.Recipient.Party ||
            draft.CustomerId != order.CustomerId || draft.OrderId != order.OrderId || draft.ContractId != order.ContractId ||
            draft.RecipientRevision != route.Revision || draft.RuleRevision != rule.Revision ||
            rule.Effective > draft.ServiceDate) throw Conflict();
        if (draft.ServiceDate.Year is < 2000 or > 2199 || draft.Months is not (0 or 1 or 3 or 6 or 12) ||
            draft.Until is { } end && (draft.Months == 0 || end < draft.ServiceDate || end.Year > 2199)) throw Invalid();
        return new(order, route, rule, draft.ServiceDate, Text(draft.Subject, 140), Optional(draft.Note, 500),
            draft.Months, draft.Until, draft.PropertyService, InvoiceTax.Preliminary(order.Net, rule, draft.Tax),
            Optional(draft.OrderReference, 100));
    }

    // Always count months from the original anchor. A short February must not move all subsequent dates.
    public static DateOnly? Next(InvoiceTerms plan, int issued)
    {
        if (plan.Months == 0) return null;
        var next = plan.ServiceDate.AddMonths(checked(issued * plan.Months));
        return next.Year > 2199 || next > plan.Until ? null : next;
    }
}
