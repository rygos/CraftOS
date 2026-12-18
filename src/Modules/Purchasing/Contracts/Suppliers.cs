using System.Text.Json.Serialization;

namespace CraftOS.Purchasing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SupplierDetails(string? Name, string? Street, string? PostalCode, string? City, string? Country,
    string? Contact, string? Email, string? Phone, bool? Active);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AddSupplier(string? Number, SupplierDetails? Details);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateSupplier(long Revision, SupplierDetails? Details, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RateSupplier(long Revision, DateOnly RatedOn, int Quality, int Punctuality, int Service, string? Note);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetAgreement(long Revision, string? Reference, DateOnly ValidFrom, DateOnly ValidThrough,
    string? Discount, string? Terms, string? Reason, bool? Withdrawn);

public sealed record SupplierRights(bool Edit, bool Rate, bool ReadAgreements, bool EditAgreements, bool Catalog);
public sealed record BuyerCompany(Guid Id, string Name);
public sealed record SupplierSummary(Guid Id, string Number, string Name, string City, bool Active);
public sealed record SupplierIndex(BuyerCompany[] Companies, SupplierRights Rights, DateOnly Today,
    SupplierSummary[] Items, Guid? Next);
public sealed record SupplierVersion(long Revision, SupplierDetails Details, string? Reason, Guid Actor, DateTime RecordedAt);
public sealed record SupplierRating(long Revision, DateOnly RatedOn, int Quality, int Punctuality, int Service,
    string Note, decimal Score, Guid Actor, DateTime RecordedAt);
public sealed record AgreementVersion(long Revision, string Reference, DateOnly ValidFrom, DateOnly ValidThrough,
    string Discount, string Terms, string Reason, bool Withdrawn, Guid Actor, DateTime RecordedAt);
public sealed record SupplierAgreements(AgreementVersion? Effective, AgreementVersion[] History);
public sealed record SupplierMaster(Guid Id, string Number, SupplierVersion[] Versions);
public sealed record SupplierProfile(Guid Id, string Number, Guid CompanyId, DateOnly On, SupplierVersion[] Versions,
    SupplierRating? Rating, SupplierRating[] Reviews,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SupplierAgreements? Agreements);
public sealed record SupplyVariant(Guid Id, string Code, string Name);
public sealed record SupplyItem(Guid Id, string Number, string Name, string SupplierNumber, SupplyVariant[] Variants);

public interface ISuppliers
{
    Task<SupplierIndex> List(Guid tenant, string? term, Guid? after, CancellationToken ct);
    Task<SupplierSummary> Register(Guid tenant, AddSupplier input, CancellationToken ct);
    Task<SupplierSummary> Update(Guid tenant, Guid id, UpdateSupplier input, CancellationToken ct);
    Task<SupplierMaster> Read(Guid tenant, Guid id, CancellationToken ct);
    Task<SupplierProfile> Profile(Guid tenant, Guid company, Guid id, DateOnly on, CancellationToken ct);
    Task<SupplierRating> Rate(Guid tenant, Guid company, Guid id, RateSupplier input, CancellationToken ct);
    Task<AgreementVersion> Agree(Guid tenant, Guid company, Guid id, SetAgreement input, CancellationToken ct);
    Task<SupplyItem> Article(Guid tenant, Guid id, string number, CancellationToken ct);
}
