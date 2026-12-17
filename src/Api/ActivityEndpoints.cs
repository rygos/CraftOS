using CraftOS.Communication.Contracts.V1;
using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CraftOS.Api;

public sealed record ActivityCursor(DateTime Before, Guid BeforeId, long BeforeRevision);
public sealed record ActivityFeed(CustomerCompany[] Companies, ActivityEntry[] Events, long Total, ActivityCursor? Next);
public interface IActivityFeed
{
    Task<ActivityFeed> Read(Guid tenantId, Guid customerId, DateTime? before, Guid? beforeId, long? beforeRevision,
        CancellationToken ct);
}

public static class ActivityEndpoints
{
    public static void MapActivities(this IEndpointRouteBuilder endpoints)
    {
        var tenant = endpoints.MapGroup("/api/v1/tenants/{tenantId:guid}").WithMetadata(new AccountAccess());
        var crm = tenant.MapGroup("/crm").WithTags("CRM");
        var customer = crm.MapGroup("/customers/{customerId:guid}");
        customer.MapGet("/activity", (Guid tenantId, Guid customerId, DateTime? before, Guid? beforeId,
            long? beforeRevision, IActivityFeed feed, CancellationToken ct) =>
            feed.Read(tenantId, customerId, before, beforeId, beforeRevision, ct));
        customer.MapGet("/notes", (Guid tenantId, Guid customerId, Guid? after, ICustomerSales sales, CancellationToken ct) =>
            sales.Notes(tenantId, customerId, after, ct));
        customer.MapGet("/notes/{id:guid}", (Guid tenantId, Guid customerId, Guid id, ICustomerSales sales, CancellationToken ct) =>
            sales.NoteById(tenantId, customerId, id, ct));
        customer.MapPost("/notes", (Guid tenantId, Guid customerId, AddNote input, ICustomerSales sales, CancellationToken ct) =>
            sales.Note(tenantId, customerId, input, ct));

        crm.MapGet("/groups", (Guid tenantId, Guid? after, ICustomerSales sales, CancellationToken ct) =>
            sales.Groups(tenantId, after, ct));
        crm.MapPost("/groups", (Guid tenantId, NewGroup input, ICustomerSales sales, CancellationToken ct) =>
            sales.CreateGroup(tenantId, input, ct));
        customer.MapPost("/group", async (Guid tenantId, Guid customerId, SelectGroup input, ICustomerSales sales, CancellationToken ct) =>
        {
            await sales.SetGroup(tenantId, customerId, input, ct);
            return TypedResults.NoContent();
        });
        crm.MapPost("/groups/{groupId:guid}/rates", (Guid tenantId, Guid groupId, NewRate input, ICustomerSales sales, CancellationToken ct) =>
            sales.CreateRate(tenantId, null, groupId, input, ct));
        customer.MapPost("/rates", (Guid tenantId, Guid customerId, NewRate input, ICustomerSales sales, CancellationToken ct) =>
            sales.CreateRate(tenantId, customerId, null, input, ct));
        customer.MapGet("/terms", (Guid tenantId, Guid customerId, string code, string currency, DateOnly date,
            ICustomerSales sales, CancellationToken ct) => sales.Terms(tenantId, customerId, code, currency, date, ct));

        crm.MapGet("/leads/upcoming", (Guid tenantId, DateOnly through, ICustomerSales sales, CancellationToken ct) =>
            sales.Upcoming(tenantId, through, ct));
        crm.MapGet("/leads", (Guid tenantId, Guid? customerId, DateOnly? dueBy, Guid? after, ICustomerSales sales, CancellationToken ct) =>
            sales.Leads(tenantId, customerId, dueBy, after, ct));
        customer.MapPost("/leads", (Guid tenantId, Guid customerId, OpenLead input, ICustomerSales sales, CancellationToken ct) =>
            sales.Start(tenantId, customerId, input, ct));
        customer.MapPut("/leads/{id:guid}", (Guid tenantId, Guid customerId, Guid id, MoveLead input, ICustomerSales sales, CancellationToken ct) =>
            sales.Move(tenantId, customerId, id, input, ct));
        customer.MapGet("/ratings", (Guid tenantId, Guid customerId, Guid? after, ICustomerSales sales, CancellationToken ct) =>
            sales.Ratings(tenantId, customerId, after, ct));
        customer.MapPost("/ratings", (Guid tenantId, Guid customerId, AddRating input, ICustomerSales sales, CancellationToken ct) =>
            sales.Feedback(tenantId, customerId, input, ct));
        crm.MapGet("/credit", (Guid tenantId, ICreditService credit, CancellationToken ct) => credit.ReadProfile(tenantId, ct));
        crm.MapPut("/credit", (Guid tenantId, CreditSetup input, ICreditService credit, CancellationToken ct) =>
            credit.SetProfile(tenantId, input, ct));
        customer.MapPost("/credit", (Guid tenantId, Guid customerId, CheckRequest request, ICreditService credit, CancellationToken ct) =>
            credit.Check(tenantId, customerId, request, ct));

        var orders = tenant.MapGroup("/projects/customers/{customerId:guid}/orders").WithTags("Projects");
        orders.MapGet("/{id:guid}", (Guid tenantId, Guid customerId, Guid id, IOrderRegister register, CancellationToken ct) =>
            register.Read(tenantId, customerId, id, ct));
        orders.MapPost("", (Guid tenantId, Guid customerId, RegisterOrder input, IOrderRegister register, CancellationToken ct) =>
            register.Register(tenantId, customerId, input, ct));
        var messages = tenant.MapGroup("/communication/customers/{customerId:guid}/messages").WithTags("Communication");
        messages.MapGet("/{id:guid}/assignees", (Guid tenantId, Guid customerId, Guid id, IInternalTasks tasks,
            CancellationToken ct) => tasks.People(tenantId, customerId, id, ct));
        messages.MapPost("/{id:guid}/tasks", (Guid tenantId, Guid customerId, Guid id, AssignTask input,
            IInternalTasks tasks, CancellationToken ct) => tasks.Assign(tenantId, customerId, id, input, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(2048));
        var tasks = tenant.MapGroup("/communication/customers/{customerId:guid}/tasks").WithTags("Communication");
        tasks.MapGet("", (Guid tenantId, Guid customerId, bool? completed, Guid? after, IInternalTasks service,
            CancellationToken ct) => service.List(tenantId, customerId, completed ?? false, after, ct));
        tasks.MapPost("/{id:guid}/completion", (Guid tenantId, Guid customerId, Guid id, IInternalTasks service,
            CancellationToken ct) => service.Finish(tenantId, customerId, id, ct));
        messages.MapGet("/{id:guid}", (Guid tenantId, Guid customerId, Guid id, IMessageStore store, CancellationToken ct) =>
            store.Read(tenantId, customerId, id, ct));
        messages.MapPost("", (Guid tenantId, Guid customerId, RecordMessage input, IMessageStore store, CancellationToken ct) =>
            store.Record(tenantId, customerId, input, ct));

        orders.MapGet("/{orderId:guid}/basis", (Guid tenantId, Guid customerId, Guid orderId,
            IOrderConversion conversion, CancellationToken ct) => conversion.Basis(tenantId, customerId, orderId, ct));
        var conversion = tenant.MapGroup("/projects/orders/from-quote/{quoteId:guid}").WithTags("Projects");
        conversion.MapGet("", (Guid tenantId, Guid quoteId, Guid companyId, long revision,
            IOrderConversion service, CancellationToken ct) => service.Prepare(tenantId, companyId, quoteId, revision, ct));
        conversion.MapPost("", (Guid tenantId, Guid quoteId, ConvertQuote input, IOrderConversion service,
            CancellationToken ct) => service.Convert(tenantId, quoteId, input, ct))
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(2048));

        var releases = tenant.MapGroup("/portal/customers/{customerId:guid}").WithTags("CustomerPortal");
        var access = releases.MapGroup("/orders/{orderId:guid}/grants");
        access.MapGet("", (Guid tenantId, Guid customerId, Guid orderId, ICustomerCases cases, CancellationToken ct) =>
            cases.Releases(tenantId, customerId, orderId, ct));
        access.MapPost("", (Guid tenantId, Guid customerId, Guid orderId, ShareCase input, ICustomerCases cases, CancellationToken ct) =>
            cases.Share(tenantId, customerId, orderId, input, ct));
        access.MapDelete("/{grantId:guid}", async (Guid tenantId, Guid customerId, Guid orderId, Guid grantId, ICustomerCases cases, CancellationToken ct) =>
        {
            await cases.Revoke(tenantId, customerId, orderId, grantId, ct);
            return TypedResults.NoContent();
        });
        releases.MapGet("/ratings", (Guid tenantId, Guid customerId, Guid? after, ICustomerCases cases, CancellationToken ct) =>
            cases.Results(tenantId, customerId, after, ct));
        var portal = endpoints.MapGroup("/api/v1/portal/{tenantId:guid}/cases").WithTags("CustomerPortal")
            .WithMetadata(new AccountAccess());
        portal.MapGet("", (Guid tenantId, Guid? after, ICustomerCases cases, CancellationToken ct) => cases.List(tenantId, after, ct));
        portal.MapPost("/{grantId:guid}/rating", async (Guid tenantId, Guid grantId, RateCase input, ICustomerCases cases, CancellationToken ct) =>
        {
            await cases.Rate(tenantId, grantId, input, ct);
            return TypedResults.NoContent();
        });
    }
}
