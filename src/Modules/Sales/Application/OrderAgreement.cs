using CraftOS.Sales.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Sales;

public static class OrderAgreement
{
    public static AcceptedOffer FromVerifiedProof(Guid tenant, QuoteView source, AcceptanceProof proof)
    {
        var offer = proof.Offer;
        var receipt = proof.Acceptance;
        if (receipt.TenantId != tenant || receipt.CustomerId != source.Customer.Id ||
            receipt.CompanyId != source.CompanyId || receipt.QuoteId != source.Id ||
            receipt.Revision != source.Revision || offer.Id != source.Id || offer.Revision != source.Revision ||
            receipt.Currency != source.Currency || receipt.Language != offer.Language) throw Unavailable();
        var original = QuoteRules.Select(source, new(source.CompanyId, source.Revision, receipt.VariantId,
            null, receipt.Language), true);
        var selected = original.Items.Where(line => line.Selected).ToArray();
        if (original.Net != receipt.Net || original.Variant != receipt.Variant ||
            !receipt.Selected.SequenceEqual(selected.Select(row => row.Id))) throw Unavailable();
        var published = offer.Variants.SingleOrDefault(v => v.Id == receipt.VariantId);
        if (published is null || published.Net != original.Net || published.Name != original.Variant ||
            !published.Items.SequenceEqual(original.Items) || !published.Packages.SequenceEqual(original.Packages) ||
            offer.Title != original.Layout.Title || offer.Recipient != original.Layout.Recipient ||
            offer.Introduction != original.Layout.Introduction || offer.Company != original.Layout.Company ||
            offer.Header != original.Layout.Header || offer.Currency != original.Currency ||
            offer.Issued != original.Issued || offer.ValidUntil != original.ValidUntil) throw Unavailable();
        return new(tenant, source.CompanyId, source.Id, source.Revision, receipt.Id, receipt.ReleaseId,
            receipt.AcceptedAt, receipt.Digest, source.Customer, offer.Company, offer.Header, offer.Recipient,
            offer.Title, offer.Introduction, offer.Language, offer.Issued, offer.ValidUntil, original.VariantId,
            original.Variant, original.Currency, original.Net, selected, original.Packages);
    }
}
