using CraftOS.Purchasing.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class PurchasingEndpoints
{
    public static void MapPurchasing(this IEndpointRouteBuilder endpoints)
    {
        var purchasing = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/purchasing")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(32768)).WithTags("Purchasing");
        var suppliers = purchasing.MapGroup("/suppliers");
        suppliers.MapGet("", (Guid tenantId, string? term, Guid? after, ISuppliers directory, CancellationToken ct) =>
            directory.List(tenantId, term, after, ct));
        suppliers.MapPost("", (Guid tenantId, AddSupplier input, ISuppliers directory, CancellationToken ct) =>
            directory.Register(tenantId, input, ct));
        suppliers.MapGet("/{id:guid}", (Guid tenantId, Guid id, ISuppliers directory, CancellationToken ct) =>
            directory.Read(tenantId, id, ct));
        suppliers.MapPost("/{id:guid}", (Guid tenantId, Guid id, UpdateSupplier input, ISuppliers directory, CancellationToken ct) =>
            directory.Update(tenantId, id, input, ct));
        suppliers.MapGet("/{id:guid}/article", (Guid tenantId, Guid id, string number, ISuppliers directory,
            CancellationToken ct) => directory.Article(tenantId, id, number, ct));

        var company = purchasing.MapGroup("/companies/{companyId:guid}/suppliers/{id:guid}");
        company.MapGet("", (Guid tenantId, Guid companyId, Guid id, DateOnly on, ISuppliers directory, CancellationToken ct) =>
            directory.Profile(tenantId, companyId, id, on, ct));
        company.MapPost("/reviews", (Guid tenantId, Guid companyId, Guid id, RateSupplier input, ISuppliers directory,
            CancellationToken ct) => directory.Rate(tenantId, companyId, id, input, ct));
        company.MapPost("/agreements", (Guid tenantId, Guid companyId, Guid id, SetAgreement input, ISuppliers directory,
            CancellationToken ct) => directory.Agree(tenantId, companyId, id, input, ct));
    }
}
