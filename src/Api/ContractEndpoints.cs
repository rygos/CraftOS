using CraftOS.Projects.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

internal static class ContractEndpoints
{
    internal static void MapContracts(this IEndpointRouteBuilder endpoints)
    {
        var orders = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/projects/customers/{customerId:guid}" +
            "/orders/{orderId:guid}/contract").WithMetadata(new AccountAccess()).WithTags("Projects");
        orders.MapGet("", (Guid tenantId, Guid customerId, Guid orderId, IOrderContracts service, CancellationToken ct) =>
            service.Contract(tenantId, customerId, orderId, ct));
        orders.MapPost("", (Guid tenantId, Guid customerId, Guid orderId, ContractAction input,
            IOrderContracts service, CancellationToken ct) =>
                service.Change(tenantId, customerId, orderId, input, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(262144));
        orders.MapGet("/deeds/{guaranteeId:guid}", (Guid tenantId, Guid customerId, Guid orderId, Guid guaranteeId,
            IOrderContracts service, CancellationToken ct) =>
                service.Deed(tenantId, customerId, orderId, guaranteeId, ct));
        var portal = endpoints.MapGroup("/api/v1/portal/{tenantId:guid}/cases/{grantId:guid}/changes")
            .WithMetadata(new AccountAccess()).WithTags("CustomerPortal");
        portal.MapGet("", (Guid tenantId, Guid grantId, IOrderContracts service, CancellationToken ct) =>
            service.Notices(tenantId, grantId, ct));
        portal.MapPost("/decision", (Guid tenantId, Guid grantId, DecideChange input,
            IOrderContracts service, CancellationToken ct) => service.Decide(tenantId, grantId, input, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(4096));
    }
}
