using System.Text.Json;
using System.Text.Json.Serialization;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class MobileAttendanceEndpoints
{
    private const int MaxBody = 65536;
    // Only this typed signed endpoint is strict. Other legacy JSON routes
    // retain their established parser and compatibility rules.
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 8
    };

    public static void MapMobileAttendance(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/v1/tenants/{tenantId:guid}/time-tracking/companies/{companyId:guid}/me/mobile-attendance",
            Deliver).WithTags("TimeTracking").WithMetadata(new AccountAccess(), new RequestSizeLimitAttribute(MaxBody))
            .Accepts<DeliverOwnAttendance>("application/json")
            .Produces<OwnAttendanceReceipt>(201).Produces<OwnAttendanceReceipt>(200)
            .Produces(400).Produces(401).Produces(403).Produces(404).Produces(409).Produces(413).Produces(415);
    }

    private static async Task<IResult> Deliver(Guid tenantId, Guid companyId, HttpRequest request,
        IOwnAttendanceReceipts service, CancellationToken ct)
    {
        if (!request.HasJsonContentType()) return Results.StatusCode(415);
        if (request.ContentLength > MaxBody) return Results.StatusCode(413);
        // Bound chunked as well as length-declared requests, without relying on
        // model binding or buffering an unbounded body. Do not log raw proofs.
        var body = new byte[MaxBody + 1];
        var length = 0;
        while (length < body.Length)
        {
            var read = await request.Body.ReadAsync(body.AsMemory(length), ct);
            if (read == 0) break;
            length += read;
        }
        if (length > MaxBody) return Results.StatusCode(413);
        DeliverOwnAttendance? input;
        try { input = JsonSerializer.Deserialize<DeliverOwnAttendance>(body.AsSpan(0, length), Strict); }
        catch (JsonException) { return Results.BadRequest(); }
        if (input is null) return Results.BadRequest();
        var result = await service.Deliver(tenantId, companyId, input, ct);
        return Results.Json(result.Receipt, statusCode: result.Created ? 201 : 200);
    }
}
