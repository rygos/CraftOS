using System.Text.Json;
using System.Text.Json.Serialization;
using CraftOS.Catalog.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Net.Http.Headers;

namespace CraftOS.Api;

// Paired source-only endpoint mapping. Register only when the protected
// catalog migration, writer, readiness and Recovery inventory are integrated.
public static class AssemblyNumberEndpoints
{
    private const int MaxBody = 16 * 1024;
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 8
    };

    public static void MapAssemblyNumberSeries(this IEndpointRouteBuilder endpoints)
    {
        var series = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/catalog/number-series/assembly")
            .WithMetadata(new AccountAccess()).WithTags("Catalog");
        series.MapGet("", (Guid tenantId, IAssemblyNumberSeries service, CancellationToken ct) =>
                service.NumberSeries(tenantId, ct))
            .Produces<AssemblyNumberSeriesView>(200).Produces(401).Produces(403).Produces(404).Produces(503);
        series.MapPost("/preview", Preview).WithMetadata(new RequestSizeLimitAttribute(MaxBody))
            .Accepts<SetAssemblyNumberSeries>("application/json")
            .Produces<AssemblyNumberSeriesPreview>(200).Produces(400).Produces(401).Produces(403)
            .Produces(404).Produces(409).Produces(413).Produces(415).Produces(503);
        series.MapPut("", Configure).WithMetadata(new RequestSizeLimitAttribute(MaxBody))
            .Accepts<SetAssemblyNumberSeries>("application/json")
            .Produces<AssemblyNumberSeriesView>(200).Produces(400).Produces(401).Produces(403)
            .Produces(404).Produces(409).Produces(413).Produces(415).Produces(503);
    }

    private static bool ExactJson(HttpRequest request)
    {
        var headers = request.Headers.ContentType;
        if (headers.Count != 1 || headers[0] is not string value ||
            !MediaTypeHeaderValue.TryParse(value, out var media) ||
            !string.Equals(media.MediaType.Value, "application/json", StringComparison.OrdinalIgnoreCase)) return false;
        if (media.Parameters.Count == 0)
            return string.Equals(value.Trim(), "application/json", StringComparison.OrdinalIgnoreCase);
        if (media.Parameters.Count != 1 || value.Count(c => c == ';') != 1) return false;
        var parameter = media.Parameters[0];
        return string.Equals(parameter.Name.Value, "charset", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(HeaderUtilities.RemoveQuotes(parameter.Value).Value, "utf-8", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<(SetAssemblyNumberSeries? Input, IResult? Error)> ReadInput(
        HttpRequest request, CancellationToken ct)
    {
        if (!ExactJson(request)) return (null, Results.StatusCode(415));
        if (request.ContentLength > MaxBody) return (null, Results.StatusCode(413));
        // Explicit cap also applies to chunked bodies, independent of server
        // metadata enforcement. No raw request values in errors or logs.
        var bytes = new byte[MaxBody + 1];
        var length = 0;
        while (length < bytes.Length)
        {
            var n = await request.Body.ReadAsync(bytes.AsMemory(length), ct);
            if (n == 0) break;
            length += n;
        }
        if (length > MaxBody) return (null, Results.StatusCode(413));
        SetAssemblyNumberSeries? input;
        try { input = JsonSerializer.Deserialize<SetAssemblyNumberSeries>(bytes.AsSpan(0, length), Strict); }
        catch (JsonException) { return (null, Results.BadRequest()); }
        return input is null ? (null, Results.BadRequest()) : (input, null);
    }

    private static async Task<IResult> Preview(Guid tenantId, HttpRequest request, IAssemblyNumberSeries service, CancellationToken ct)
    {
        var (input, error) = await ReadInput(request, ct);
        if (error is not null) return error;
        return Results.Json(await service.PreviewNumberSeries(tenantId, input!, ct));
    }

    private static async Task<IResult> Configure(Guid tenantId, HttpRequest request, IAssemblyNumberSeries service, CancellationToken ct)
    {
        var (input, error) = await ReadInput(request, ct);
        if (error is not null) return error;
        return Results.Json(await service.ConfigureNumberSeries(tenantId, input!, ct));
    }
}
