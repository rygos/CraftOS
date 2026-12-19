using System.Text.Json.Serialization;

namespace CraftOS.Purchasing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InquiryTarget(Guid? DemandId, Guid? ProductId, Guid? VariantId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AskSuppliers(InquiryTarget? Target, string? Quantity, Guid[]? SupplierIds,
    bool Test = false, string? TestCase = null);

public sealed record InquirySupplier(Guid Id, string Number, string Name, string Article, string Source);
public sealed record InquiryOptions(Guid? DemandId, Guid ProductId, string Number, string Name, SupplyVariant[] Variants,
    Guid? VariantId, string? Unit, string? Currency, string? Quantity, string? Problem, InquirySupplier[] Suppliers);
public sealed record InquiryOffer(DateTimeOffset AsOf, DateTimeOffset ExpiresAt, string Pack, int PriceQuantity,
    string BaseQuantity, string NetPrice, string UnitNet, string TotalNet, string Available, bool Complete);
public sealed record SupplierAnswer(Guid RequestId, InquirySupplier Supplier, string? Problem, InquiryOffer? Offer);
public sealed record InquiryComparison(DateTimeOffset CheckedAt, string Quantity, string Unit, string Currency,
    SupplierAnswer[] Answers);

public interface IPriceInquiries
{
    Task<InquiryOptions> Options(Guid tenant, Guid company, InquiryTarget target, CancellationToken ct);
    Task<InquiryComparison> Compare(Guid tenant, Guid company, AskSuppliers input, CancellationToken ct);
}
