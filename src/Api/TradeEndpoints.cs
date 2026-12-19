using System.Text.Json.Serialization;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public sealed record TradeRoute(string Id, string Standard, string? Release, bool Local);
public sealed record TradeLink(Guid CompanyId, string Company, Guid SupplierId, string Supplier,
    string Number, string Article, TradeRoute[] Routes);
public sealed record TradeOptions(DateOnly Today, TradeLink[] Links);
public sealed record TradePart(int Position, string Number, string Description, int Quantity);
public sealed record TradeProduct(string SupplierPid, string ManufacturerPid, string Description,
    string? DataSheet, string? Drawing, TradePart[] Parts);
public sealed record TradeCompany(string Server, string Id, string Name, string? Street, string? PostalCode,
    string? City, string? Country);
public sealed record TradeResult(string Standard, string? Reference, string Status, string? Problem,
    TradeProduct? Product = null, TradeCompany? Company = null, ShopDraft? Cart = null, bool Test = true);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TradeQuery(Guid CompanyId, Guid SupplierId, string? Profile, Guid? VariantId,
    bool Test, string? Scenario = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AdoptTrade(string? Ticket, DateOnly NeededBy, string? Warehouse, bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EdiQuery(Guid SupplierId, long Sequence, long Revision, bool Confirmed,
    string? Reference = null, string? Scenario = null);

public interface ITradeDesk
{
    Task<TradeOptions> Options(Guid tenant, Guid product, CancellationToken ct);
    Task<TradeResult> Request(Guid tenant, Guid product, TradeQuery query, CancellationToken ct);
    Task<Guid[]> Adopt(Guid tenant, Guid product, AdoptTrade command, CancellationToken ct);
    Task<TradeRoute> EdiOptions(Guid tenant, Guid company, Guid order, CancellationToken ct);
    Task<PurchaseFile> Dispatch(Guid tenant, Guid company, Guid order, EdiQuery query, CancellationToken ct);
    Task<PurchaseFile> Answer(Guid tenant, Guid company, Guid order, EdiQuery query, CancellationToken ct);
}

public static class TradeEndpoints
{
    public static void MapTrade(this IEndpointRouteBuilder endpoints)
    {
        var trade = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/trade")
            .WithMetadata(new AccountAccess()).WithTags("Purchasing");
        var articles = trade.MapGroup("/products/{productId:guid}");
        articles.MapGet("", (Guid tenantId, Guid productId, ITradeDesk service, CancellationToken ct) =>
            service.Options(tenantId, productId, ct));
        articles.MapPost("/requests", (Guid tenantId, Guid productId, TradeQuery query, ITradeDesk service,
            CancellationToken ct) => service.Request(tenantId, productId, query, ct))
            .WithMetadata(new RequestSizeLimitAttribute(4096));
        articles.MapPost("/demands", (Guid tenantId, Guid productId, AdoptTrade command, ITradeDesk service,
            CancellationToken ct) => service.Adopt(tenantId, productId, command, ct))
            .WithMetadata(new RequestSizeLimitAttribute(524288));
        var edi = trade.MapGroup("/companies/{companyId:guid}/orders/{orderId:guid}/edi")
            .WithMetadata(new RequestSizeLimitAttribute(4096));
        edi.MapGet("", (Guid tenantId, Guid companyId, Guid orderId, ITradeDesk service, CancellationToken ct) =>
            service.EdiOptions(tenantId, companyId, orderId, ct));
        edi.MapPost("/dispatch", (Guid tenantId, Guid companyId, Guid orderId, EdiQuery query,
            ITradeDesk service, CancellationToken ct) => service.Dispatch(tenantId, companyId, orderId, query, ct));
        edi.MapPost("/answer", (Guid tenantId, Guid companyId, Guid orderId, EdiQuery query,
            ITradeDesk service, CancellationToken ct) => service.Answer(tenantId, companyId, orderId, query, ct));
    }
}
