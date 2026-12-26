using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class OrderEndpoints
{
    public static void MapOrderDocuments(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapContracts();
        var tenant = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}").WithMetadata(new AccountAccess());
        var settings = tenant.MapGroup("/projects/companies/{companyId:guid}/order-series").WithTags("Projects");
        settings.MapGet("", (Guid tenantId, Guid companyId, IOrderDocuments service, CancellationToken ct) =>
            service.Series(tenantId, companyId, ct));
        settings.MapPost("/preview", (Guid tenantId, Guid companyId, SetOrderSeries input, IOrderDocuments service,
            CancellationToken ct) => service.Preview(tenantId, companyId, input, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(2048));
        settings.MapPut("", (Guid tenantId, Guid companyId, SetOrderSeries input, IOrderDocuments service,
            CancellationToken ct) => service.Configure(tenantId, companyId, input, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(2048));
        var letters = tenant.MapGroup("/projects/customers/{customerId:guid}/orders/{orderId:guid}/confirmation")
            .WithTags("Projects");
        letters.MapGet("", (Guid tenantId, Guid customerId, Guid orderId, IOrderDocuments service,
            CancellationToken ct) => service.Inspect(tenantId, customerId, orderId, ct));
        letters.MapPost("", (Guid tenantId, Guid customerId, Guid orderId, IssueConfirmation input,
            IOrderDocuments service, CancellationToken ct) => service.Issue(tenantId, customerId, orderId, input, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(2048));
        letters.MapGet("/pdf", async (Guid tenantId, Guid customerId, Guid orderId, IOrderDocuments service,
            IConfirmationPrinter printer, HttpContext context, CancellationToken ct) =>
        {
            var copy = await service.Inspect(tenantId, customerId, orderId, ct);
            if (copy.IssuedAt is not DateTime at) throw new CustomerException(CustomerError.NotFound);
            var file = printer.Print(copy.Letter, at);
            await service.Inspect(tenantId, customerId, orderId, ct);
            return Download(context, orderId, file);
        });

        tenant.MapPost("/portal/customers/{customerId:guid}/orders/{orderId:guid}/grants/{grantId:guid}/confirmation",
            (Guid tenantId, Guid customerId, Guid orderId, Guid grantId, ShareConfirmation input,
                ICustomerCases service, CancellationToken ct) =>
                service.Send(tenantId, customerId, orderId, grantId, input, ct))
            .WithTags("CustomerPortal").WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(2048));
        endpoints.MapGet("/api/v1/portal/{tenantId:guid}/cases/{grantId:guid}/confirmation/pdf",
            async (Guid tenantId, Guid grantId, ICustomerCases service, HttpContext context, CancellationToken ct) =>
                Download(context, grantId, await service.Confirmation(tenantId, grantId, ct)))
            .WithMetadata(new AccountAccess()).WithTags("CustomerPortal");
    }

    private static IResult Download(HttpContext context, Guid id, byte[] pdf)
    {
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.File(pdf, "application/pdf", $"Auftragsbestaetigung-{id}.pdf");
    }
}
