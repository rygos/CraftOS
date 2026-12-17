using System.Text.Json.Serialization;

namespace CraftOS.Sales.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuoteLetter(Guid FormId, long Edition, string? Title, string? Message);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuoteAssembly(Guid AssemblyId, Guid EditionId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuoteItemInput(string? Kind, string? Group, [property: JsonRequired] bool Selected,
    string? Name, string? EnglishName, string? Quantity, string? Unit, string? UnitNet,
    QuoteAssembly? Assembly, Guid? EstimateId, string? Package, string? EnglishPackage);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuoteVariantInput(string? Name, string? EnglishName, QuoteItemInput[]? Items);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NewQuote(Guid RequestId, Guid CompanyId, Guid CustomerId, long CustomerRevision,
    DateOnly Issued, DateOnly ValidUntil, string? Currency, QuoteLetter? German, QuoteLetter? English,
    QuoteVariantInput[]? Variants);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SelectQuote(Guid CompanyId, long Revision, Guid VariantId, Guid[]? Selected, string? Language);

public sealed record QuoteRights(bool Compose, bool Print, bool Assemblies, bool Estimates, bool Release, bool Proof,
    bool Orders, bool Gaeb = false);
public sealed record QuoteRow(Guid Id, long Revision, string Title, DateOnly Issued, DateOnly ValidUntil, string Currency,
    string State, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? AcceptedRevision);
public sealed record QuotePage(QuoteRights Rights, QuoteRow[] Items, Guid? Next);
public sealed record QuoteAvailability(bool Enabled);
public sealed record QuoteDay(DateOnly Date, int Count);
public sealed record QuoteOverview(int Total, int Active, int Expiring, QuoteDay[] Days, QuoteRow[] Recent);
public sealed record QuoteAddress(Guid Id, string Kind, string Street, string PostalCode, string City, string Country);
public sealed record QuoteCustomer(Guid Id, long Revision, string Number, string Name, QuoteAddress[] Addresses);
public sealed record QuoteLayout(Guid FormId, long Edition, string Brand, string Color, string? Logo, string Company,
    string Header, string Recipient, string Title, string Introduction);
public sealed record ComponentReference(Guid Id, string Name, string Quantity, string Unit);
public sealed record AssemblyReference(Guid Id, Guid EditionId, long Revision, string Number, string Kind,
    ComponentReference[] Components);
public sealed record QuoteItem(Guid Id, string Kind, string? Group, bool Selected, string Name, string? EnglishName,
    string Quantity, string Unit, string UnitNet, string Net, AssemblyReference? Assembly, Guid? EstimateId,
    string? Package, string? EnglishPackage);
public sealed record EquipmentTotal(string Name, string? EnglishName, string Net);
public sealed record QuoteVariant(Guid Id, string Name, string? EnglishName, QuoteItem[] Items,
    EquipmentTotal[] Packages, string Net);
public sealed record QuoteView(Guid Id, long Revision, Guid CompanyId, QuoteCustomer Customer, DateOnly Issued,
    DateOnly ValidUntil, string Currency, QuoteLayout German, QuoteLayout? English, QuoteVariant[] Variants,
    Guid ActorId, DateTime OccurredAt, string State = "draft",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? AcceptedRevision = null);
public sealed record QuotePrintLine(Guid Id, string Name, string Kind, string? Group, bool Selected, string Quantity,
    string Unit, string UnitNet, string Net, string? Package);
public sealed record PackagePrice(string Name, string Net);
public sealed record QuotePrint(Guid Id, long Revision, Guid VariantId, string Variant, string Language, string Currency,
    DateOnly Issued, DateOnly ValidUntil, QuoteLayout Layout, QuotePrintLine[] Items, PackagePrice[] Packages, string Net);

public interface IQuotes
{
    Task<QuoteAvailability> Availability(Guid tenantId, Guid companyId, CancellationToken ct);
    Task<QuoteOverview> Overview(Guid tenantId, Guid companyId, DateOnly through, CancellationToken ct);
    Task<QuotePage> List(Guid tenantId, Guid companyId, Guid? after, CancellationToken ct);
    Task<QuoteView> Create(Guid tenantId, NewQuote input, CancellationToken ct);
    Task<QuoteView> Revise(Guid tenantId, Guid id, ReviseQuote input, CancellationToken ct);
    Task<QuoteHistory> History(Guid tenantId, Guid companyId, Guid id, long? before, CancellationToken ct);
    Task<QuoteView> Read(Guid tenantId, Guid companyId, Guid id, long revision, CancellationToken ct);
    Task<QuotePrint> Select(Guid tenantId, Guid id, SelectQuote input, CancellationToken ct);
    Task<QuotePrint> Document(Guid tenantId, Guid companyId, Guid id, long revision, Guid variantId,
        string language, CancellationToken ct);
}
