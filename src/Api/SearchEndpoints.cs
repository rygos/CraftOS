using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SearchInput(string? Query, string? Scope, int Offset = 0);
public sealed record SearchHit(string Module, Guid Id, string Title, string Source, string Excerpt, long? Version);
public sealed record SearchResults(int Customers, int Documents, SearchHit[] Items, int? Next);

public interface IGlobalSearch
{
    Task<SearchResults> Find(Guid tenantId, SearchInput input, CancellationToken ct);
}

public static class SearchEndpoints
{
    public static void MapSearch(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/api/v1/tenants/{tenantId:guid}/search",
            (Guid tenantId, SearchInput input, IGlobalSearch service, CancellationToken ct) =>
                service.Find(tenantId, input, ct))
            .WithMetadata(new AccountAccess()).WithTags("Search");
}
