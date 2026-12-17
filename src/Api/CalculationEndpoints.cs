using CraftOS.Sales.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public interface IEstimatePrinter
{
    byte[] Create(EstimateView estimate);
}

public static class CalculationEndpoints
{
    public static void MapCalculations(this IEndpointRouteBuilder endpoints)
    {
        var sales = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/sales")
            .WithMetadata(new AccountAccess()).WithTags("Sales");
        sales.MapGet("/cost-policy", (Guid tenantId, ICalculations service, CancellationToken ct) =>
            service.Workspace(tenantId, ct));
        sales.MapPut("/cost-policy", (Guid tenantId, SetCostPolicy input, ICalculations service, CancellationToken ct) =>
            service.Configure(tenantId, input, ct));
        var ledger = sales.MapGroup("/calculations");
        ledger.MapGet("", (Guid tenantId, Guid? after, ICalculations service, CancellationToken ct) =>
            service.List(tenantId, false, after, ct));
        ledger.MapPost("", (Guid tenantId, RunCalculation input, ICalculations service, CancellationToken ct) =>
            service.Run(tenantId, input, ct)).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(262144));
        ledger.MapGet("/{id:guid}", (Guid tenantId, Guid id, ICalculations service, CancellationToken ct) =>
            service.Read(tenantId, id, ct));
        var estimates = sales.MapGroup("/estimates");
        estimates.MapGet("", (Guid tenantId, Guid? after, ICalculations service, CancellationToken ct) =>
            service.List(tenantId, true, after, ct));
        estimates.MapGet("/{id:guid}", (Guid tenantId, Guid id, ICalculations service, CancellationToken ct) =>
            service.Estimate(tenantId, id, ct));
        estimates.MapGet("/{id:guid}/pdf", async (Guid tenantId, Guid id, ICalculations service,
            IEstimatePrinter printer, HttpContext context, CancellationToken ct) =>
        {
            var estimate = await service.Estimate(tenantId, id, ct);
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return TypedResults.File(printer.Create(estimate), "application/pdf", $"Kostenvoranschlag-{id}.pdf");
        });
    }
}
