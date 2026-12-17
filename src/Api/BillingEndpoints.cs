using CraftOS.Billing.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class BillingEndpoints
{
    public static void MapBilling(this IEndpointRouteBuilder endpoints)
    {
        var billing = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/billing")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(32768)).WithTags("Billing");
        billing.MapGet("", (Guid tenantId, IBilling invoices, CancellationToken ct) => invoices.Index(tenantId, ct));
        var company = billing.MapGroup("/companies/{companyId:guid}");
        company.MapGet("", (Guid tenantId, Guid companyId, Guid? after, IBilling invoices, CancellationToken ct) =>
            invoices.List(tenantId, companyId, after, ct));
        company.MapPost("/rules", (Guid tenantId, Guid companyId, SetInvoiceRule input, IBilling invoices, CancellationToken ct) =>
            invoices.Configure(tenantId, companyId, input, ct));
        var parties = company.MapGroup("/customers/{customerId:guid}");
        parties.MapGet("/recipient", (Guid tenantId, Guid companyId, Guid customerId, IBilling invoices, CancellationToken ct) =>
            invoices.Recipient(tenantId, companyId, customerId, ct));
        parties.MapPost("/recipient", (Guid tenantId, Guid companyId, Guid customerId, SetInvoiceRecipient input,
            IBilling invoices, CancellationToken ct) => invoices.Verify(tenantId, companyId, customerId, input, ct));
        parties.MapGet("/orders/{orderId:guid}", (Guid tenantId, Guid companyId, Guid customerId, Guid orderId,
            IBilling invoices, CancellationToken ct) => invoices.Source(tenantId, companyId, customerId, orderId, ct));

        var files = company.MapGroup("/files");
        files.MapPost("", (Guid tenantId, Guid companyId, NewInvoice input, IBilling invoices, CancellationToken ct) =>
            invoices.Create(tenantId, companyId, input, ct));
        files.MapGet("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, IBilling invoices, CancellationToken ct) =>
            invoices.Read(tenantId, companyId, id, ct));
        files.MapPost("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, InvoiceAction input,
            IBilling invoices, CancellationToken ct) => invoices.Revise(tenantId, companyId, id, input, ct));
        files.MapPost("/{id:guid}/payments", (Guid tenantId, Guid companyId, Guid id, RecordInvoicePayment input,
            IBilling invoices, CancellationToken ct) => invoices.RecordPayment(tenantId, companyId, id, input, ct));
        files.MapPost("/{id:guid}/run", (Guid tenantId, Guid companyId, Guid id, InvoiceTrigger input,
            IBilling invoices, CancellationToken ct) => invoices.Run(tenantId, companyId, id, input, ct));

        var copies = company.MapGroup("/invoices/{invoiceId:guid}");
        copies.MapPost("/dispatch", (Guid tenantId, Guid companyId, Guid invoiceId, DispatchInvoice input,
            IBilling invoices, CancellationToken ct) => invoices.Dispatch(tenantId, companyId, invoiceId, input, ct));
        copies.MapGet("/original", (Guid tenantId, Guid companyId, Guid invoiceId, IBilling invoices,
            HttpContext context, CancellationToken ct) => Download(context, invoices.Download(tenantId, companyId, invoiceId, false, ct)));
        copies.MapGet("/receipt", (Guid tenantId, Guid companyId, Guid invoiceId, IBilling invoices,
            HttpContext context, CancellationToken ct) => Download(context, invoices.Download(tenantId, companyId, invoiceId, true, ct)));
    }

    private static async Task<IResult> Download(HttpContext context, Task<InvoiceCopy> load)
    {
        var copy = await load;
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return copy.Format == "ubl"
            ? Results.File(copy.Content, "application/xml", copy.Number + ".xml")
            : Results.File(copy.Content, "application/pdf", copy.Number + ".pdf");
    }
}
