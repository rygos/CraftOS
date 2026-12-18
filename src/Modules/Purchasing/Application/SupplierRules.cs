using System.Globalization;
using System.Net.Mail;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Purchasing;

public static class SupplierRules
{
    private static readonly TimeZoneInfo PurchasingZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static DateOnly BusinessDay(DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, PurchasingZone));

    public static string Number(string? value) => CatalogNumber.Normalize(value) ?? throw Invalid();

    public static string Text(string? value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(c => char.IsControl(c) ||
            char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)) throw Invalid();
        return value.Trim();
    }

    private static string? Optional(string? value, int limit) => value is null ? null : Text(value, limit);

    public static SupplierDetails Details(SupplierDetails? input)
    {
        if (input?.Active is null) throw Invalid();
        var country = Text(input.Country, 2);
        var email = Optional(input.Email, 254);
        if (country.Length != 2 || !country.All(char.IsAsciiLetter) ||
            email is not null && (!MailAddress.TryCreate(email, out var mail) || mail.Address != email)) throw Invalid();
        return new SupplierDetails(Text(input.Name, 140), Text(input.Street, 140), Text(input.PostalCode, 16),
            Text(input.City, 100), country.ToUpperInvariant(), Optional(input.Contact, 100), email,
            Optional(input.Phone, 40), input.Active);
    }

    public static DateOnly Date(DateOnly day) => day.Year is >= 1900 and <= 9998 ? day : throw Invalid();

    public static SupplierRating Rating(RateSupplier input, DateOnly today, Guid actor, DateTime recordedAt)
    {
        if (Date(input.RatedOn) > today || input.Quality is < 1 or > 5 || input.Punctuality is < 1 or > 5 ||
            input.Service is < 1 or > 5 || input.Revision < 0 || input.Revision == long.MaxValue) throw Invalid();
        var score = decimal.Round((input.Quality + input.Punctuality + input.Service) / 3m, 2, MidpointRounding.AwayFromZero);
        return new(input.Revision + 1, input.RatedOn, input.Quality, input.Punctuality, input.Service,
            Text(input.Note, 500), score, actor, recordedAt);
    }

    public static SupplierRating? RatedOn(IEnumerable<SupplierRating> reviews, DateOnly on) =>
        reviews.Where(r => r.RatedOn <= on).OrderByDescending(r => r.RatedOn).ThenByDescending(r => r.Revision).FirstOrDefault();

    private static string Discount(string? value)
    {
        if (value is not { Length: >= 1 and <= 5 } || !char.IsAsciiDigit(value[0]) || !char.IsAsciiDigit(value[^1]) ||
            value.Any(c => !char.IsAsciiDigit(c) && c != '.') ||
            value.IndexOf('.') is var dot && dot >= 0 && value.Length - dot > 3 ||
            !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) ||
            amount >= 100m) throw Invalid();
        return amount.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static IEnumerable<AgreementVersion> Current(IEnumerable<AgreementVersion> versions) =>
        versions.GroupBy(r => r.Reference).Select(g => g.OrderByDescending(r => r.Revision).First());

    public static AgreementVersion? Effective(IEnumerable<AgreementVersion> versions, DateOnly on) =>
        Current(versions).SingleOrDefault(r => !r.Withdrawn && r.ValidFrom <= on && on <= r.ValidThrough);

    public static AgreementVersion Agreement(SetAgreement input, AgreementVersion[] history, Guid actor, DateTime recordedAt)
    {
        var reference = Number(input.Reference);
        var reason = Text(input.Reason, 300);
        if (Date(input.ValidFrom) > Date(input.ValidThrough) || input.Withdrawn is null) throw Invalid();
        var current = Current(history).ToArray();
        var previous = current.SingleOrDefault(r => r.Reference == reference);
        if ((previous?.Revision ?? 0) != input.Revision) throw Conflict();
        var version = new AgreementVersion(input.Revision + 1, reference, input.ValidFrom, input.ValidThrough,
            Discount(input.Discount), Text(input.Terms, 800), reason, input.Withdrawn.Value, actor, recordedAt);
        if (version.Withdrawn)
        {
            if (previous is null || previous.Withdrawn || previous.ValidFrom != version.ValidFrom ||
                previous.ValidThrough != version.ValidThrough || previous.Terms != version.Terms ||
                previous.Discount != version.Discount) throw Invalid();
        }
        else if (current.Any(r => r.Reference != reference && !r.Withdrawn &&
            r.ValidThrough >= version.ValidFrom && r.ValidFrom <= version.ValidThrough)) throw Conflict();
        return version;
    }
}
