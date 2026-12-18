using CraftOS.Inventory.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class CountEndpoints
{
    public static void MapCounts(this RouteGroupBuilder warehouse)
    {
        var counts = warehouse.MapGroup("/counts");
        counts.MapGet("", (Guid tenantId, Guid companyId, Guid warehouseId, bool? closed, Guid? after,
            IStockCounts book, CancellationToken ct) =>
            book.Counts(tenantId, companyId, warehouseId, closed == true, after, ct));
        counts.MapPost("/scan", (Guid tenantId, Guid companyId, Guid warehouseId, ScanPlace input,
            IStockCounts book, CancellationToken ct) => book.Scan(tenantId, companyId, warehouseId, input, ct));
        counts.MapPost("", (Guid tenantId, Guid companyId, Guid warehouseId, EnterCount input,
            IStockCounts book, CancellationToken ct) => book.Enter(tenantId, companyId, warehouseId, input, ct));
        var entry = counts.MapGroup("/{countId:guid}");
        entry.MapGet("", (Guid tenantId, Guid companyId, Guid warehouseId, Guid countId, long? before,
            IStockCounts book, CancellationToken ct) => book.Count(tenantId, companyId, warehouseId, countId, before, ct));
        entry.MapPost("/recounts", (Guid tenantId, Guid companyId, Guid warehouseId, Guid countId, RepeatCount input,
            IStockCounts book, CancellationToken ct) => book.Recount(tenantId, companyId, warehouseId, countId, input, ct));
        entry.MapPost("/reviews", (Guid tenantId, Guid companyId, Guid warehouseId, Guid countId, ReviewCount input,
            IStockCounts book, CancellationToken ct) => book.Review(tenantId, companyId, warehouseId, countId, input, ct));
    }
}
