namespace CraftOS.Sales.Contracts.V1;

// Only the agreed commercial terms leave Sales. The signature stays in the acceptance store.
public sealed record AcceptedOffer(Guid TenantId, Guid CompanyId, Guid Id, long Revision, Guid AcceptanceId,
    Guid ReleaseId, DateTime AcceptedAt, string Digest, QuoteCustomer Customer, string Company, string Header,
    string Recipient, string Title, string Introduction, string Language, DateOnly Issued, DateOnly ValidUntil,
    Guid VariantId, string Variant, string Currency, string Net, QuotePrintLine[] Selected, PackagePrice[] Packages);

public interface IAcceptedOffers
{
    Task<AcceptedOffer> OrderSource(Guid tenantId, Guid companyId, Guid id, long revision, CancellationToken ct);
}
