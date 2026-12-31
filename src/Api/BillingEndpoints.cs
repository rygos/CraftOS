using CraftOS.Billing.Contracts.V1;
using CraftOS.Identity.Contracts.V1;
using CraftOS.Purchasing.Contracts.V1;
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

        parties.MapGet("/orders/{orderId:guid}/draft-rules-v1", async (HttpContext context, Guid tenantId,
            Guid companyId, Guid customerId, Guid orderId, Guid quoteId, long quoteRevision, Guid contractId,
            int edition, Guid recipientId, long routeRevision, IActiveSession session, IBilling invoices, CancellationToken ct) =>
        {
            var query = context.Request.Query;
            if (query.Count != 6 || query.Any(pair => pair.Value.Count != 1) ||
                context.Request.Method != HttpMethods.Get ||
                context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>()?.CanHaveBody != false)
                return Results.BadRequest();
            await session.Check(ct);
            var rules = await invoices.DraftRules(tenantId, companyId, customerId, orderId,
                new(quoteId, quoteRevision, contractId, edition, recipientId, routeRevision), ct);
            await session.Check(ct);
            ct.ThrowIfCancellationRequested();
            return Results.Ok(rules);
        });

        var files = company.MapGroup("/files");
        files.MapPost("", (Guid tenantId, Guid companyId, NewInvoice input, IBilling invoices, CancellationToken ct) =>
            invoices.Create(tenantId, companyId, input, ct));
        files.MapGet("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, IBilling invoices, CancellationToken ct) =>
            invoices.Read(tenantId, companyId, id, ct));
        files.MapPost("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, InvoiceAction input,
            IBilling invoices, CancellationToken ct) => invoices.Revise(tenantId, companyId, id, input, ct));
        files.MapPost("/{id:guid}/correction", (Guid tenantId, Guid companyId, Guid id, PrepareCorrection input,
            IBilling invoices, CancellationToken ct) => invoices.Correct(tenantId, companyId, id, input, ct));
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
        copies.MapPost("/formats", (Guid tenantId, Guid companyId, Guid invoiceId, PrepareElectronicCopy input,
            IBilling invoices, CancellationToken ct) => invoices.ConvertInvoice(tenantId, companyId, invoiceId, input, ct));
        copies.MapGet("/zugferd", (Guid tenantId, Guid companyId, Guid invoiceId, IBilling invoices,
            HttpContext context, CancellationToken ct) => Download(context, invoices.Hybrid(tenantId, companyId, invoiceId, ct)));

        var account = copies.MapGroup("/account");
        account.MapGet("", (Guid tenantId, Guid companyId, Guid invoiceId, IBilling invoices, CancellationToken ct) =>
            invoices.Receivable(tenantId, companyId, invoiceId, ct));
        account.MapPost("", (Guid tenantId, Guid companyId, Guid invoiceId, PaymentCommand input,
            IBilling invoices, CancellationToken ct) => invoices.Payment(tenantId, companyId, invoiceId, input, ct));
        account.MapGet("/qr", (Guid tenantId, Guid companyId, Guid invoiceId, IBilling invoices, CancellationToken ct) =>
            invoices.TransferCode(tenantId, companyId, invoiceId, ct));
        account.MapPost("/test-reply", (Guid tenantId, Guid companyId, Guid invoiceId, TestPaymentReply input,
            IBilling invoices, CancellationToken ct) => invoices.TestReply(tenantId, companyId, invoiceId, input, ct));
        account.MapPost("/confirm", (Guid tenantId, Guid companyId, Guid invoiceId, ProviderNotice input,
            IBilling invoices, CancellationToken ct) => invoices.ConfirmPayment(tenantId, companyId, invoiceId, input, ct));

        var inbox = company.MapGroup("/incoming");
        inbox.MapGet("", (Guid tenantId, Guid companyId, Guid? after, IBilling invoices, CancellationToken ct) =>
            invoices.Inbox(tenantId, companyId, after, ct));
        inbox.MapPost("", (Guid tenantId, Guid companyId, ReceiveInvoice input, IBilling invoices, CancellationToken ct) =>
            invoices.Receive(tenantId, companyId, input, ct)).WithMetadata(new RequestSizeLimitAttribute(5700000));
        inbox.MapGet("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, IBilling invoices, CancellationToken ct) =>
            invoices.Incoming(tenantId, companyId, id, ct));
        inbox.MapGet("/{id:guid}/original", (Guid tenantId, Guid companyId, Guid id, IBilling invoices,
            HttpContext context, CancellationToken ct) => Download(context, invoices.IncomingOriginal(tenantId, companyId, id, ct)));
        inbox.MapPost("/{id:guid}/transfer", (Guid tenantId, Guid companyId, Guid id, TransferInvoice input,
            IBilling invoices, CancellationToken ct) => invoices.Transfer(tenantId, companyId, id, input, ct));
        var purchases = company.MapGroup("/purchases");
        purchases.MapGet("", async (Guid tenantId, Guid companyId, Guid? after, IBilling invoices,
            IInvoiceMatching matches, CancellationToken ct) =>
        {
            var page = await invoices.Purchases(tenantId, companyId, after, ct);
            var ids = page.Items.Select(item => item.IncomingId).ToArray();
            return page with { Matched = await matches.Matched(tenantId, companyId, ids, ct) };
        });
        purchases.MapGet("/{incomingId:guid}/match", (Guid tenantId, Guid companyId, Guid incomingId,
            IInvoiceMatching matches, CancellationToken ct) => matches.Inspect(tenantId, companyId, incomingId, ct));
        purchases.MapPost("/{incomingId:guid}/match", (Guid tenantId, Guid companyId, Guid incomingId,
            ConfirmMatch input, IInvoiceMatching matches, CancellationToken ct) =>
            matches.Confirm(tenantId, companyId, incomingId, input, ct));
    }

    private static async Task<IResult> Download(HttpContext context, Task<InvoiceCopy> load)
    {
        var copy = await load;
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        if (copy.Format == "binary") return Results.File(copy.Content, "application/octet-stream", copy.Number + ".bin");
        return copy.Format == "ubl"
            ? Results.File(copy.Content, "application/xml", copy.Number + ".xml")
            : Results.File(copy.Content, "application/pdf", copy.Number + ".pdf");
    }
}
