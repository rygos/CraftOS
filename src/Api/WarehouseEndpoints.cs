using CraftOS.Inventory.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class WarehouseEndpoints
{
    public static void MapStorage(this RouteGroupBuilder inventory)
    {
        var company = inventory.MapGroup("/companies/{companyId:guid}");
        var warehouses = company.MapGroup("/warehouses");
        warehouses.MapGet("", (Guid tenantId, Guid companyId, IWarehouses book, CancellationToken ct) =>
            book.Directory(tenantId, companyId, ct));
        warehouses.MapPost("", (Guid tenantId, Guid companyId, RegisterWarehouse input, IWarehouses book,
            CancellationToken ct) => book.Register(tenantId, companyId, input, ct));

        var warehouse = warehouses.MapGroup("/{warehouseId:guid}");
        warehouse.MapCounts();
        warehouse.MapGet("", (Guid tenantId, Guid companyId, Guid warehouseId, Guid? after,
            IWarehouses book, CancellationToken ct) => book.View(tenantId, companyId, warehouseId, after, ct));
        warehouse.MapPost("/places", (Guid tenantId, Guid companyId, Guid warehouseId, AddPlace input,
            IWarehouses book, CancellationToken ct) => book.Add(tenantId, companyId, warehouseId, input, ct));
        warehouse.MapGet("/access", (Guid tenantId, Guid companyId, Guid warehouseId, IWarehouses book,
            CancellationToken ct) => book.Members(tenantId, companyId, warehouseId, ct));
        warehouse.MapPost("/access", (Guid tenantId, Guid companyId, Guid warehouseId, AssignWarehouse input,
            IWarehouses book, CancellationToken ct) => book.Assign(tenantId, companyId, warehouseId, input, ct));
        warehouse.MapGet("/places/{placeId:guid}/permits", (Guid tenantId, Guid companyId, Guid warehouseId,
            Guid placeId, IWarehouses book, CancellationToken ct) =>
            book.Permits(tenantId, companyId, warehouseId, placeId, ct));
        warehouse.MapPost("/places/{placeId:guid}/permits", (Guid tenantId, Guid companyId, Guid warehouseId,
            Guid placeId, SetStoragePermit input, IWarehouses book, CancellationToken ct) =>
            book.Permit(tenantId, companyId, warehouseId, placeId, input, ct));

        var hazards = company.MapGroup("/levels/{id:guid}/safety");
        hazards.MapGet("", (Guid tenantId, Guid companyId, Guid id, IWarehouses book, CancellationToken ct) =>
            book.Hazards(tenantId, companyId, id, ct));
        hazards.MapPost("", (Guid tenantId, Guid companyId, Guid id, DescribeHazard input,
            IWarehouses book, CancellationToken ct) => book.Describe(tenantId, companyId, id, input, ct));
        hazards.MapPost("/decisions", (Guid tenantId, Guid companyId, Guid id, DecideSafety input,
            IWarehouses book, CancellationToken ct) => book.Decide(tenantId, companyId, id, input, ct));
    }
}
