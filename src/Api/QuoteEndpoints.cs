using CraftOS.Sales.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class QuoteEndpoints
{
    public static void MapQuotes(this IEndpointRouteBuilder endpoints)
    {
        var quotes = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/sales/quotes")
            .WithMetadata(new AccountAccess()).WithTags("Sales");
        MapApprovals(quotes, endpoints);
        quotes.MapGet("/availability", (Guid tenantId, Guid companyId, IQuotes service, CancellationToken ct) =>
            service.Availability(tenantId, companyId, ct));
        quotes.MapGet("/overview", (Guid tenantId, Guid companyId, DateOnly through, IQuotes service, CancellationToken ct) =>
            service.Overview(tenantId, companyId, through, ct));
        quotes.MapGet("", (Guid tenantId, Guid companyId, Guid? after, IQuotes service, CancellationToken ct) =>
            service.List(tenantId, companyId, after, ct));
        quotes.MapPost("", (Guid tenantId, NewQuote input, IQuotes service, CancellationToken ct) =>
            service.Create(tenantId, input, ct)).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(262144));
        quotes.MapGet("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, long revision,
            IQuotes service, CancellationToken ct) => service.Read(tenantId, companyId, id, revision, ct));
        quotes.MapGet("/{id:guid}/revisions", (Guid tenantId, Guid companyId, Guid id, long? before,
            IQuotes service, CancellationToken ct) => service.History(tenantId, companyId, id, before, ct));
        quotes.MapPost("/{id:guid}/revisions", (Guid tenantId, Guid id, ReviseQuote input, IQuotes service,
            CancellationToken ct) => service.Revise(tenantId, id, input, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(131072));
        quotes.MapPost("/{id:guid}/selection", (Guid tenantId, Guid id, SelectQuote input, IQuotes service, CancellationToken ct) =>
            service.Select(tenantId, id, input, ct)).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(16384));
        quotes.MapGet("/{id:guid}/pdf", async (Guid tenantId, Guid companyId, Guid id, long revision, Guid variantId,
            string language, IQuotes service, IQuotePrinter printer, HttpContext context, CancellationToken ct) =>
        {
            var document = await service.Document(tenantId, companyId, id, revision, variantId, language, ct);
            var file = printer.Create(document);
            await service.Document(tenantId, companyId, id, revision, variantId, language, ct);
            context.Response.Headers.CacheControl = "private, no-store";
            context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return TypedResults.File(file, "application/pdf", $"Angebot-{id}-{revision}-{language}.pdf");
        });
    }

    private static void MapApprovals(RouteGroupBuilder quotes, IEndpointRouteBuilder endpoints)
    {
        var internalOffer = quotes.MapGroup("/{id:guid}");
        internalOffer.MapGet("/approval", (Guid tenantId, Guid companyId, Guid id, long revision,
            IQuoteApprovals service, CancellationToken ct) => service.Status(tenantId, companyId, id, revision, ct));
        internalOffer.MapPost("/release", (Guid tenantId, Guid id, ReleaseQuote input,
            IQuoteApprovals service, CancellationToken ct) => service.Release(tenantId, id, input, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(4096));
        internalOffer.MapPost("/withdraw", (Guid tenantId, Guid id, WithdrawQuote input,
            IQuoteApprovals service, CancellationToken ct) => service.Withdraw(tenantId, id, input, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(4096));
        internalOffer.MapGet("/acceptance", (Guid tenantId, Guid companyId, Guid id, long revision,
            IQuoteApprovals service, CancellationToken ct) => service.Evidence(tenantId, companyId, id, revision, ct));

        internalOffer.MapGet("/acceptance/pdf", (Guid tenantId, Guid companyId, Guid id, long revision,
            IQuoteApprovals service, IQuotePrinter printer, HttpContext context, CancellationToken ct) =>
                Receipt(() => service.Evidence(tenantId, companyId, id, revision, ct), printer, context));

        var portal = endpoints.MapGroup("/api/v1/portal/{tenantId:guid}/quotes")
            .WithMetadata(new AccountAccess()).WithTags("CustomerPortal");
        portal.MapGet("", (Guid tenantId, Guid? after, IPortalQuotes service, CancellationToken ct) =>
            service.List(tenantId, after, ct));
        portal.MapGet("/{releaseId:guid}", (Guid tenantId, Guid releaseId, IPortalQuotes service, CancellationToken ct) =>
            service.Read(tenantId, releaseId, ct));
        portal.MapPost("/{releaseId:guid}/accept", (Guid tenantId, Guid releaseId, AcceptQuote input,
            IPortalQuotes service, CancellationToken ct) => service.Accept(tenantId, releaseId, input, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(65536));
        portal.MapGet("/{releaseId:guid}/acceptance", (Guid tenantId, Guid releaseId, IPortalQuotes service,
            CancellationToken ct) => service.Evidence(tenantId, releaseId, ct));
        portal.MapGet("/{releaseId:guid}/acceptance/pdf", (Guid tenantId, Guid releaseId, IPortalQuotes service,
            IQuotePrinter printer, HttpContext context, CancellationToken ct) =>
                Receipt(() => service.Evidence(tenantId, releaseId, ct), printer, context));
    }

    private static async Task<IResult> Receipt(Func<Task<AcceptanceProof>> read, IQuotePrinter printer, HttpContext context)
    {
        var proof = await read();
        var file = printer.Create(proof);
        await read();
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.File(file, "application/pdf", $"Annahme-{proof.Offer.Id}-{proof.Offer.Revision}.pdf");
    }
}
