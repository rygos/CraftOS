// Standalone synthetic Kestrel transport target. No CraftOS Host, database,
// authentication, business data, external services or normal app registration.
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Http.Features;

const string Parent = "/home/mobile/qa-private";
const string Endpoint = "/api/v1/system/info";
const int Port = 5443;

try
{
    var run = Environment.GetEnvironmentVariable("CRAFTOS_QA_RUN");
    if (!OperatingSystem.IsLinux() || args.Length != 0 || run is null || !Regex.IsMatch(run, "\\A[a-f0-9]{32}\\z",
            RegexOptions.CultureInvariant))
        throw new InvalidOperationException();
    var hostname = "craftos-" + run + ".test";
    var directory = Path.Combine(Parent, run);
    // The later supervisor has already verified the exact generated fixture
    // and owner/mode/no-link path. No alternate paths or certificate inputs.
    if (!Directory.Exists(Parent) || !Directory.Exists(directory)
        || new DirectoryInfo(Parent).LinkTarget is not null
        || new DirectoryInfo(directory).LinkTarget is not null)
        throw new InvalidOperationException();
    var certificatePath = Path.Combine(directory, "server.pem");
    var keyPath = Path.Combine(directory, "server-key.pem");
    foreach (var path in new[] { certificatePath, keyPath })
    {
        if (!File.Exists(path) || new FileInfo(path).LinkTarget is not null
            || File.GetUnixFileMode(path) != (UnixFileMode.UserRead | UnixFileMode.UserWrite))
            throw new InvalidOperationException();
    }
    using var certificate = X509Certificate2.CreateFromPemFile(certificatePath, keyPath);
    if (!certificate.HasPrivateKey)
        throw new CryptographicException();

    var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
    {
        Args = Array.Empty<string>(),
        EnvironmentName = Environments.Production
    });
    builder.Configuration.Sources.Clear();
    builder.Logging.ClearProviders();
    builder.WebHost.ConfigureKestrel(options =>
    {
        options.AddServerHeader = false;
        options.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(10);
        options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);
        options.Limits.MaxRequestBodySize = 0;
        options.Listen(IPAddress.Loopback, Port, listener =>
        {
            listener.Protocols = HttpProtocols.Http1;
            listener.UseHttps(certificate);
        });
    });

    var app = builder.Build();
    // Exactly one synthetic GET. No redirect, route parameters, credentials,
    // cookies, request body, query string or other accepted endpoint.
    app.Run(async context =>
    {
        context.Response.Headers["Connection"] = "close";
        if (!context.Request.IsHttps || context.Request.Host.Host != hostname
            || context.Request.Host.Port != Port || context.Request.Method != HttpMethods.Get
            || context.Request.Path.Value != Endpoint || context.Request.QueryString.HasValue
            || context.Features.Get<IHttpRequestFeature>()?.RawTarget != Endpoint
            || context.Request.ContentLength is > 0
            || context.Request.Headers.ContainsKey("Transfer-Encoding")
            || context.Request.Headers.ContainsKey("Authorization")
            || context.Request.Headers.ContainsKey("Cookie"))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync("{\"product\":\"CraftOS\",\"apiVersion\":\"v1\"}");
    });
    await app.RunAsync();
    return 0;
}
catch (Exception)
{
    // Fixed diagnostic only; never output a path, certificate, key or request.
    Console.Error.WriteLine("Synthetic mobile HTTPS backend failed.");
    return 1;
}
