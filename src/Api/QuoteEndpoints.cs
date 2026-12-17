using CraftOS.Sales.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public interface IQuotePrinter
{
    byte[] Create(QuotePrint document);
}

public static class QuoteEndpoints
{
    public static void MapQuotes(this IEndpointRouteBuilder endpoints)
    {
        var quotes = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/sales/quotes")
            .WithMetadata(new AccountAccess()).WithTags("Sales");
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
}
