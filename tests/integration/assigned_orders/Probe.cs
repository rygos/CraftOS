using System.Net;
using System.Text.Json;
using CraftOS.Api;
using CraftOS.Host;
using CraftOS.Projects.Contracts.V1;

// Test-only in-process requests. No listener or route. Auth and network policy run in the real middleware.
internal static class AssignedOrdersProbe
{
    private sealed record Input(string Access, Guid Tenant, Guid Company, Guid Customer, Guid Project,
        AssignedOrderCursor? After);

    public static async Task Run(WebApplication app)
    {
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
