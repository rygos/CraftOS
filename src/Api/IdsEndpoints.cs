using System.Text.Json.Serialization;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public sealed class IdsReturn;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenShop(Guid SupplierId);
public sealed record ShopDraft(DateOnly? Issued, CartReview? Review, string? Digest, Guid[]? DemandIds);

public interface IIdsConnect
{
    Task<ShopSession> Open(Guid tenant, Guid company, OpenShop input, string origin, CancellationToken ct);
    bool Receive(string token, string origin, string content);
    Task<ShopDraft> Review(Guid tenant, Guid company, Guid session, CancellationToken ct);
    Task<Guid[]> Take(Guid tenant, Guid company, Guid session, TakeCart input, CancellationToken ct);
    Task Cancel(Guid tenant, Guid company, Guid session, CancellationToken ct);
}

public static class IdsEndpoints
{
    public static void MapIds(this IEndpointRouteBuilder endpoints)
    {
        var ids = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/purchasing/companies/{companyId:guid}/ids")
            .WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(4096)).WithTags("Purchasing");
        ids.MapPost("", (Guid tenantId, Guid companyId, OpenShop input, HttpContext context,
            IIdsConnect service, CancellationToken ct) =>
            service.Open(tenantId, companyId, input, context.Request.Headers.Origin.ToString(), ct));
        ids.MapGet("/{id:guid}", (Guid tenantId, Guid companyId, Guid id, IIdsConnect service, CancellationToken ct) =>
            service.Review(tenantId, companyId, id, ct));
        ids.MapPost("/{id:guid}/demands", (Guid tenantId, Guid companyId, Guid id, TakeCart input,
            IIdsConnect service, CancellationToken ct) => service.Take(tenantId, companyId, id, input, ct));
        ids.MapDelete("/{id:guid}", async (Guid tenantId, Guid companyId, Guid id, IIdsConnect service,
            CancellationToken ct) =>
        {
            await service.Cancel(tenantId, companyId, id, ct);
            return TypedResults.NoContent();
        });
        endpoints.MapPost("/api/v1/ids/return/{token}", Receive)
            .WithMetadata(new PublicSignIn(), new IdsReturn(), new RequestSizeLimitAttribute(140000))
            .RequireRateLimiting("ids-return").WithTags("Purchasing");
    }

    private static async Task<IResult> Receive(string token, HttpContext context, IIdsConnect service, CancellationToken ct)
    {
        var request = context.Request;
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        if (token.Length != 64 || request.Query.Count != 0 || !request.HasFormContentType ||
            !string.Equals(request.ContentType?.Split(';')[0].Trim(), "multipart/form-data", StringComparison.OrdinalIgnoreCase) ||
            request.ContentLength is not (> 0 and <= 140000)) return TypedResults.BadRequest();
        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(new FormOptions
            {
                MultipartBodyLengthLimit = 131072, ValueCountLimit = 1, MultipartHeadersCountLimit = 8,
                MultipartHeadersLengthLimit = 2048, MultipartBoundaryLengthLimit = 128
            }, ct);
        }
        catch (Exception error) when (error is InvalidDataException or IOException)
        {
            return TypedResults.BadRequest();
        }
        if (form.Files.Count != 0 || form.Count != 1 || form["warenkorb"].Count != 1)
            return TypedResults.BadRequest();
        var test = service.Receive(token, request.Headers.Origin.ToString(), form["warenkorb"].ToString());
        if (test) return TypedResults.NoContent();
        context.Response.Headers.Location = "/ids/rueckgabe";
        return TypedResults.StatusCode(StatusCodes.Status303SeeOther);
    }
}
