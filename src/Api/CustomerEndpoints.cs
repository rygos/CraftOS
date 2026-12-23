using System.Text.Json.Serialization;
using CraftOS.CRM.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateCustomer(Guid RequestId, [property: JsonRequired] CustomerInput Customer);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EditCustomer(long Revision, [property: JsonRequired] CustomerInput Customer);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArchiveCustomer(long Revision, [property: JsonRequired] bool Archived);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SearchCustomers(string? Term, string? Kind, bool Archived, Guid? After);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SearchContacts(string? Term, Guid? After);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EditContact(long Revision, string? Name, string? Email, string? Phone);

public static class CustomerEndpoints
{
    public static void MapCustomers(this IEndpointRouteBuilder endpoints)
    {
        var crm = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}/crm")
            .WithTags("CRM").WithMetadata(new AccountAccess());
        crm.MapCustomerAddresses();
        var numbers = crm.MapGroup("/number-series/{kind}").WithTags("CRM");
        numbers.MapGet("", (Guid tenantId, string kind, ICrmNumberSeries service, CancellationToken ct) =>
            service.NumberSeries(tenantId, kind, ct));
        numbers.MapPost("/preview", (Guid tenantId, string kind, SetCrmNumberSeries body, ICrmNumberSeries service, CancellationToken ct) =>
            service.PreviewNumberSeries(tenantId, kind, body, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(2048));
        numbers.MapPut("", (Guid tenantId, string kind, SetCrmNumberSeries body, ICrmNumberSeries service, CancellationToken ct) =>
            service.ConfigureNumberSeries(tenantId, kind, body, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(2048));
        crm.MapGet("/customers/summary", (Guid tenantId, ICustomers service, CancellationToken ct) =>
            service.Counts(tenantId, ct));
        crm.MapGet("/customers/{id:guid}/candidates",
            (Guid tenantId, Guid id, Guid? after, ICustomerConsolidation service, CancellationToken ct) =>
                service.Candidates(tenantId, id, after, ct));
        crm.MapGet("/customers/{id:guid}/sources",
            (Guid tenantId, Guid id, Guid? after, ICustomerConsolidation service, CancellationToken ct) =>
                service.Sources(tenantId, id, after, ct));
        crm.MapPost("/customers/{id:guid}/merge",
            (Guid tenantId, Guid id, ConfirmMerge body, ICustomerConsolidation service, CancellationToken ct) =>
                service.Merge(tenantId, id, body, ct));
        crm.MapPost("/customers/search", (Guid tenantId, SearchCustomers body, ICustomers service, CancellationToken ct) =>
            service.Search(tenantId, body.Term, body.Kind, body.Archived, body.After, ct));
        crm.MapGet("/customers/{id:guid}", (Guid tenantId, Guid id, ICustomers service, CancellationToken ct) =>
            service.Read(tenantId, id, ct));
        crm.MapPost("/customers", async (Guid tenantId, CreateCustomer body, ICustomers service, CancellationToken ct) =>
        {
            var detail = await service.Create(tenantId, body.RequestId, body.Customer, ct);
            return TypedResults.Created($"/api/v1/tenants/{tenantId}/crm/customers/{detail.Customer.Id}", detail);
        });
        crm.MapPut("/customers/{id:guid}", (Guid tenantId, Guid id, EditCustomer body, ICustomers service, CancellationToken ct) =>
            service.Update(tenantId, id, body.Revision, body.Customer, ct));
        crm.MapPut("/customers/{id:guid}/archive", (Guid tenantId, Guid id, ArchiveCustomer body, ICustomers service, CancellationToken ct) =>
            service.SetArchived(tenantId, id, body.Revision, body.Archived, ct));
        crm.MapPost("/contacts/search", (Guid tenantId, SearchContacts body, ICustomers service, CancellationToken ct) =>
            service.FindContacts(tenantId, body.Term, body.After, ct));
        crm.MapPut("/contacts/{id:guid}", (Guid tenantId, Guid id, EditContact body, ICustomers service, CancellationToken ct) =>
            service.UpdateContact(tenantId, id, body.Revision, body.Name, body.Email, body.Phone, ct));
    }
}
