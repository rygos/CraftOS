using System.Text.Json.Serialization;
using CraftOS.CRM.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateProperty(string? Number, string? Name, Guid? RequestId = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NameProperty(long Revision, string? Name);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArchiveProperty(long Revision, [property: JsonRequired] bool Archived);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateNode(long Revision, Guid? ParentId, string? Kind, string? Name);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeRelation(long Revision, string? Role, [property: JsonRequired] Guid? CustomerId, DateOnly Since);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReferenceInput(Guid CustomerId, Guid PropertyId);

public sealed record ReferencePreview(string Label, PropertyReference Reference);

public interface IReferencePreviews
{
    Task<ReferencePreview> Quotation(Guid tenantId, ReferenceInput input, CancellationToken ct);
    Task<ReferencePreview> Visit(Guid tenantId, ReferenceInput input, CancellationToken ct);
}

public static class PropertyEndpoints
{
    public static void MapProperties(this IEndpointRouteBuilder endpoints)
    {
        var tenant = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}").WithMetadata(new AccountAccess());
        var properties = tenant.MapGroup("/crm/properties/{propertyId:guid}").WithTags("CRM");
        var byCustomer = tenant.MapGroup("/crm/customers/{customerId:guid}/properties").WithTags("CRM");
        byCustomer.MapGet("", (Guid tenantId, Guid customerId, bool? archived, Guid? after, IProperties service, CancellationToken ct) =>
            service.Properties(tenantId, customerId, archived == true, after, ct));
        byCustomer.MapPost("", (Guid tenantId, Guid customerId, CreateProperty body, IProperties service, CancellationToken ct) =>
            service.AddProperty(tenantId, customerId, body.Number, body.Name, body.RequestId, ct));
        properties.MapGet("", (Guid tenantId, Guid propertyId, IProperties service, CancellationToken ct) =>
            service.Property(tenantId, propertyId, ct));
        properties.MapPut("", (Guid tenantId, Guid propertyId, NameProperty body, IProperties service, CancellationToken ct) =>
            service.RenameProperty(tenantId, propertyId, body.Revision, body.Name, ct));
        properties.MapPut("/archive", (Guid tenantId, Guid propertyId, ArchiveProperty body, IProperties service, CancellationToken ct) =>
            service.ArchiveProperty(tenantId, propertyId, body.Revision, body.Archived, ct));
        properties.MapPost("/nodes", (Guid tenantId, Guid propertyId, CreateNode body, IProperties service, CancellationToken ct) =>
            service.AddNode(tenantId, propertyId, body.Revision, body.ParentId, body.Kind, body.Name, ct));
        properties.MapPut("/nodes/{nodeId:guid}", (Guid tenantId, Guid propertyId, Guid nodeId, NameProperty body,
            IProperties service, CancellationToken ct) =>
            service.RenameNode(tenantId, propertyId, body.Revision, nodeId, body.Name, ct));
        properties.MapDelete("/nodes/{nodeId:guid}", (Guid tenantId, Guid propertyId, Guid nodeId, long revision,
            IProperties service, CancellationToken ct) =>
            service.RemoveNode(tenantId, propertyId, revision, nodeId, ct));
        properties.MapPut("/relations", (Guid tenantId, Guid propertyId, ChangeRelation body,
            IProperties service, CancellationToken ct) =>
            service.ChangeRelation(tenantId, propertyId, body.Revision, body.Role, body.CustomerId, body.Since, ct));
        tenant.MapPost("/sales/quotation-subject", (Guid tenantId, ReferenceInput input, IReferencePreviews service, CancellationToken ct) =>
            service.Quotation(tenantId, input, ct)).WithTags("Sales");
        tenant.MapPost("/field-service/visit-site", (Guid tenantId, ReferenceInput input, IReferencePreviews service, CancellationToken ct) =>
            service.Visit(tenantId, input, ct)).WithTags("FieldService");
    }
}
