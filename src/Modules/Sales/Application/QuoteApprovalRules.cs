using System.Globalization;
using CraftOS.Sales.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Sales;

public static class QuoteApprovalRules
{
    public static bool InTerm(DateOnly issued, DateOnly validUntil, DateTime utc)
    {
        var today = DateOnly.FromDateTime(utc);
        return issued <= today && today <= validUntil;
    }

    public static PublishedQuote Publish(QuoteView source, ReleaseQuote input, DateTime utc)
    {
        if (input.UserId == Guid.Empty || input.Language is not ("de" or "en")) throw Invalid();
        if (source.CompanyId != input.CompanyId || source.Customer.Id != input.CustomerId) throw Missing();
        if (source.Revision != input.Revision || !InTerm(source.Issued, source.ValidUntil, utc)) throw Conflict();
        var documents = source.Variants.Select(v => QuoteRules.Select(source,
            new(source.CompanyId, source.Revision, v.Id, null, input.Language), true)).ToArray();
        var layout = documents[0].Layout;
        var variants = documents.Select(d =>
        {
            var net = d.Net.Replace('.', ',') + " " + d.Currency;
            var declaration = d.Language == "de"
                ? $"Ich nehme das Angebot „{layout.Title}“, Stand {d.Revision}, in der Variante „{d.Variant}“ für {net} netto an."
                : $"I accept the quotation “{layout.Title}”, revision {d.Revision}, option “{d.Variant}”, for {d.Net} {d.Currency} net.";
            return new PublishedVariant(d.VariantId, d.Variant, d.Net, declaration, d.Items, d.Packages);
        }).ToArray();
        return new(source.Id, source.Revision, input.Language, source.Currency, source.Issued, source.ValidUntil,
            layout.Title, layout.Company, layout.Header, layout.Brand, layout.Color, layout.Logo, layout.Recipient,
            layout.Introduction, variants);
    }

    public static SignedAcceptance Sign(Guid tenantId, Guid companyId, Guid customerId, Guid userId,
        PortalQuote publication, AcceptQuote input, DateTime utc)
    {
        if (userId == Guid.Empty) throw Forbidden();
        var offer = publication.Offer;
        if (publication.Accepted || !InTerm(offer.Issued, offer.ValidUntil, utc) ||
            offer.Id != input.QuoteId || offer.Revision != input.Revision || publication.Digest != input.Digest)
            throw Conflict();
        var variant = offer.Variants.SingleOrDefault(v => v.Id == input.VariantId) ?? throw Invalid();
        if (variant.Net != input.Net || offer.Currency != input.Currency) throw Conflict();
        var name = CostMath.Label(input.SignedName, 100);
        if (!input.Confirmed || !name.Any(char.IsLetter) ||
            name.Any(c => char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator
                or UnicodeCategory.ParagraphSeparator)) throw Invalid();
        ValidateInk(input.Ink);
        return new(Guid.CreateVersion7(), tenantId, companyId, customerId, publication.ReleaseId, offer.Id, offer.Revision,
            userId, publication.Digest, offer.Language, variant.Id, variant.Name,
            variant.Items.Where(i => i.Selected).Select(i => i.Id).ToArray(), offer.Currency, variant.Net,
            variant.Declaration, utc, name, input.Ink);
    }

    private static void ValidateInk(InkPoint[][]? ink)
    {
        if (ink is null) return;
        if (ink.Length is 0 or > 32) throw Invalid();
        var total = 0;
        foreach (var stroke in ink)
        {
            if (stroke is not { Length: >= 2 } || (total += stroke.Length) > 1600 ||
                stroke.Any(p => p is null || p.X is < 0 or > 640 || p.Y is < 0 or > 200) ||
                stroke.All(p => p == stroke[0])) throw Invalid();
        }
    }
}
