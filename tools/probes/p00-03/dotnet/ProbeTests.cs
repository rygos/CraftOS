using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;
using Testcontainers.PostgreSql;
using Xunit;

public sealed class ProbeTests
{
    [Fact]
    public void PostgreSqlProviderGeneratesSchemaWithoutConnecting()
    {
        var options = new DbContextOptionsBuilder<ProbeDb>()
            .UseNpgsql("Host=127.0.0.1;Database=craftos_probe")
            .Options;
        using var db = new ProbeDb(options);
        Assert.Contains("CREATE TABLE", db.Database.GenerateCreateScript());
        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", db.Database.ProviderName);
        Assert.NotNull(typeof(PostgreSqlBuilder).Assembly);
        Assert.NotNull(typeof(OtlpExporterOptions).Assembly);
    }

    [Fact]
    public async Task ServesOpenApiAndSignalRNegotiationOnLoopback()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddOpenApi();
        builder.Services.AddSignalR();
        builder.Services.AddOpenTelemetry().WithTracing(t => t.AddAspNetCoreInstrumentation());
        await using var app = builder.Build();
        app.MapGet("/ping", () => Results.Ok("pong"));
        app.MapOpenApi();
        app.MapHub<ProbeHub>("/events");
        await app.StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var openApi = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json", cancellationToken));
        Assert.StartsWith("3.1.", openApi.RootElement.GetProperty("openapi").GetString());
        Assert.True(openApi.RootElement.GetProperty("paths").TryGetProperty("/ping", out _));
        using var negotiation = await client.PostAsync("/events/negotiate?negotiateVersion=1", null, cancellationToken);
        Assert.True(negotiation.IsSuccessStatusCode);
    }
}

public sealed class ProbeHub : Hub;
public sealed class ProbeDb(DbContextOptions<ProbeDb> options) : DbContext(options)
{
    public DbSet<ProbeRow> Rows => Set<ProbeRow>();
}
public sealed class ProbeRow { public int Id { get; set; } }
