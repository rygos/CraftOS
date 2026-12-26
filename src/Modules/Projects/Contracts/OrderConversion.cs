using System.Text.Json.Serialization;

namespace CraftOS.Projects.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConvertQuote(Guid CompanyId, long Revision, Guid AcceptanceId, string? Number = null,
    long? SeriesRevision = null);

public sealed record OrderAddress(Guid Id, string Kind, string Street, string PostalCode, string City, string Country);
public sealed record OrderItem(Guid Id, string Kind, string? Group, string Name, string Quantity, string Unit,
    string UnitNet, string Net, string? Package);
public sealed record OrderPackage(string Name, string Net);
public sealed record OrderTerms(Guid QuoteId, long Revision, Guid AcceptanceId, Guid ReleaseId,
    DateTime AcceptedAt, string Digest, Guid CompanyId, string Company, string Header, Guid CustomerId,
    long CustomerRevision, string CustomerNumber, string CustomerName, OrderAddress[] Addresses, string Recipient,
    string Title, string Introduction, string Language, DateOnly Issued, DateOnly ValidUntil, Guid VariantId,
    string Variant, string Currency, string Net, OrderItem[] Items, OrderPackage[] Packages);
public sealed record ConversionResult(OrderTerms Terms, OrderEntry? Order, Guid? ConvertedBy, bool CanCreate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NumberMode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? SeriesRevision = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NumberExhausted = false);

public interface IOrderConversion
{
    Task<ConversionResult> Prepare(Guid tenantId, Guid companyId, Guid quoteId, long revision, CancellationToken ct);
    Task<ConversionResult> Convert(Guid tenantId, Guid quoteId, ConvertQuote input, CancellationToken ct);
    Task<ConversionResult> Basis(Guid tenantId, Guid customerId, Guid orderId, CancellationToken ct);
}
