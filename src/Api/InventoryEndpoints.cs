using CraftOS.Inventory.Contracts.V1;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class InventoryEndpoints
{
    public static void MapInventory(this IEndpointRouteBuilder endpoints)
    {
        var stock = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/inventory")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(16384)).WithTags("Inventory");
        stock.MapGet("/access", (Guid tenantId, IStockBook book, CancellationToken ct) => book.Access(tenantId, ct));

        stock.MapStorage();
        var levels = stock.MapGroup("/companies/{companyId:guid}/levels");
        levels.MapJournal();
        levels.MapGet("", (Guid tenantId, Guid companyId, string? warehouse, Guid? after,
            IReplenishment plans, CancellationToken ct) => plans.List(tenantId, companyId, warehouse, after, ct));
        levels.MapPost("", (Guid tenantId, Guid companyId, StartStock input,
            IStockBook book, CancellationToken ct) => book.Open(tenantId, companyId, input, ct));
        levels.MapGet("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, long? before,
            IStockBook book, CancellationToken ct) => book.History(tenantId, companyId, id, before, ct));
        levels.MapPost("/{id:guid}/policies", (Guid tenantId, Guid companyId, Guid id,
            SetLevels input, IStockBook book, CancellationToken ct) => book.Change(tenantId, companyId, id, input, ct));
        levels.MapPost("/{id:guid}/movements", (Guid tenantId, Guid companyId, Guid id,
            PostStockEntry input, IStockBook book, CancellationToken ct) => book.Post(tenantId, companyId, id, input, ct));
        levels.MapGet("/{id:guid}/proposal", (Guid tenantId, Guid companyId, Guid id,
            IReplenishment plans, CancellationToken ct) => plans.Read(tenantId, companyId, id, ct));
        levels.MapPost("/{id:guid}/demands", (Guid tenantId, Guid companyId, Guid id,
            TakeProposal input, IReplenishment plans, CancellationToken ct) => plans.Take(tenantId, companyId, id, input, ct));
    }
}
