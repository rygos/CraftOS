using System.Net;
using System.Text.Json;
using CraftOS.Api;
using CraftOS.Host;
using CraftOS.Projects.Contracts.V1;
using Microsoft.AspNetCore.Http.Features;

// Test-only in-process requests. No listener or route. Auth and network policy run in the real middleware.
internal static class AssignedOrdersProbe
{
    private sealed record Input(string Access, Guid Tenant, Guid Company, Guid Customer, Guid Project,
        AssignedOrderCursor? After);

    private sealed record BodyDetection(bool CanHaveBody) : IHttpRequestBodyDetectionFeature;

    // Kestrel supplies the feature. Invoke the actual handler directly to
    // also cover a server or adapter that cannot prove the body is absent.
    private static async Task CheckVisitBody(WebApplication app)
    {
        var visit = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>().Single(endpoint =>
                endpoint.RoutePattern.RawText?.EndsWith("/{assignmentId:guid}/labels-v2", StringComparison.Ordinal) == true);
        foreach (var detection in new BodyDetection?[] { null, new(true) })
        {
            await using var scope = app.Services.CreateAsyncScope();
            var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            var tenant = Guid.NewGuid();
            var company = Guid.NewGuid();
            var assignment = Guid.NewGuid();
            context.Request.Method = HttpMethods.Get;
            context.Request.Scheme = "https";
            context.Request.RouteValues = new RouteValueDictionary(new { tenantId = tenant.ToString("D"),
                companyId = company.ToString("D"), assignmentId = assignment.ToString("D") });
            var target = $"/api/v1/tenants/{tenant:D}/scheduling/companies/{company:D}/mobile-orders/{assignment:D}/labels-v2";
            context.Request.Path = target;
            context.Features.Get<IHttpRequestFeature>()!.RawTarget = target;
            context.Features.Set<IHttpRequestBodyDetectionFeature>(detection);
            await visit.RequestDelegate!(context);
            if (context.Response.StatusCode != StatusCodes.Status404NotFound)
                throw new InvalidOperationException("Visit detail requires an explicitly bodyless request.");
        }
    }

    public static async Task Run(WebApplication app)
    {
        await CheckVisitBody(app);
        var options = JsonSerializerOptions.Web;
        ((IApplicationBuilder)app).Run(async context =>
        {
            var input = context.Features.Get<Input>()!;
            var reader = context.RequestServices.GetRequiredService<AssignedOrderReader>();
            var page = await reader.Read(input.Tenant, input.Company, input.Customer,
                input.Project, input.After, context.RequestAborted);
            context.Features.Set(page);
        });
        var invoke = ((IApplicationBuilder)app).Build();
        while (await Console.In.ReadLineAsync() is { } line)
        {
            var input = JsonSerializer.Deserialize<Input>(line, options)!;
            await using var scope = app.Services.CreateAsyncScope();
            var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            context.Request.Method = HttpMethods.Get;
            context.Connection.RemoteIpAddress = IPAddress.Loopback;
            context.Request.Headers.Authorization = "Bearer " + input.Access;
            context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new AccountAccess()), "test"));
            context.Features.Set(input);
            await invoke(context);
            var page = context.Features.Get<AssignedOrderPage>();
            await Console.Error.WriteLineAsync(JsonSerializer.Serialize(new { context.Response.StatusCode, page }, options));
        }
    }
}
