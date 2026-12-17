using CraftOS.Catalog.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public static class AssemblyEndpoints
{
    public static void MapAssemblies(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/catalog/assemblies")
            .WithMetadata(new AccountAccess()).WithTags("Catalog");
        group.MapGet("", (Guid tenantId, string? number, Guid? after, IAssemblies service, CancellationToken ct) =>
            service.List(tenantId, number, after, ct));
        group.MapPost("", (Guid tenantId, NewAssembly input, IAssemblies service, CancellationToken ct) =>
            service.Create(tenantId, input, ct));
        group.MapGet("/{id:guid}", (Guid tenantId, Guid id, Guid? editionId, IAssemblies service, CancellationToken ct) =>
            service.Read(tenantId, id, editionId, ct));
        group.MapGet("/{id:guid}/versions", (Guid tenantId, Guid id, long? beforeRevision, IAssemblies service, CancellationToken ct) =>
            service.Versions(tenantId, id, beforeRevision, ct));
        group.MapPost("/{id:guid}/versions", (Guid tenantId, Guid id, ReviseAssembly input, IAssemblies service, CancellationToken ct) =>
            service.Revise(tenantId, id, input, ct));
        group.MapPost("/{id:guid}/resolve", (Guid tenantId, Guid id, ResolveAssembly input, IAssemblies service, CancellationToken ct) =>
            service.Resolve(tenantId, id, input, ct));
    }
}
