using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http;
using Microsoft.AspNetCore.Routing;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace CraftOS.Host;

internal static partial class Monitoring
{
    private const string Service = "craftos-host";
    private const string Instrumentation = "CraftOS.Host";
    private static readonly ActivitySource Source = new(Instrumentation);
    private static readonly Meter Meter = new(Instrumentation);
    private static readonly Counter<long> Requests = Meter.CreateCounter<long>("craftos.http.requests");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("craftos.http.duration", "s");

    public static bool Configure(WebApplicationBuilder builder)
    {
        var configured = builder.Configuration["CRAFTOS_OTLP_ENDPOINT"];
        Uri? collector = null;
        if (!string.IsNullOrEmpty(configured))
        {
            // Deliberately local-only. Do not send to arbitrary destinations, follow
            // redirects, inherit proxy credentials or echo invalid configuration.
            if (!Uri.TryCreate(configured, UriKind.Absolute, out collector) ||
                collector.Scheme != Uri.UriSchemeHttp || !IPAddress.TryParse(collector.DnsSafeHost, out var address) ||
                !IPAddress.IsLoopback(address) || collector.Port is < 1024 or > 65535 ||
                collector.UserInfo.Length != 0 || collector.AbsolutePath != "/" ||
                collector.Query.Length != 0 || collector.Fragment.Length != 0)
                return false;
        }

        builder.Logging.ClearProviders();
        builder.Logging.AddJsonConsole(options =>
        {
            options.TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
            options.UseUtcTimestamp = true;
        });
        // Clear category/provider rules after configuration is bound. An allowlist
        // is the output boundary; no Console override can re-enable raw request,
        // EF, PostgreSQL or health-check exception logs.
        builder.Services.PostConfigure<LoggerFilterOptions>(options =>
        {
            options.Rules.Clear();
            options.Rules.Add(new LoggerFilterRule(null, null, null, (_, category, level) =>
                level >= LogLevel.Information && category is "CraftOS.Host.Requests" or "Microsoft.Hosting.Lifetime"));
        });

        if (collector is not null)
        {
            builder.Services.AddOpenTelemetry()
                .ConfigureResource(resource => resource.Clear().AddService(Service))
                .WithTracing(tracing => tracing.AddSource(Instrumentation)
                    .AddOtlpExporter(options => ConfigureExporter(options, new Uri(collector, "/v1/traces"))))
                .WithMetrics(metrics => metrics.AddMeter(Instrumentation)
                    .AddView("craftos.http.duration", new ExplicitBucketHistogramConfiguration
                    {
                        Boundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10]
                    })
                    .AddOtlpExporter((options, reader) =>
                    {
                        ConfigureExporter(options, new Uri(collector, "/v1/metrics"));
                        reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = 5000;
                    }));
        }
        return true;
    }

    private static void ConfigureExporter(OtlpExporterOptions options, Uri endpoint)
    {
        options.Endpoint = endpoint;
        options.Protocol = OtlpExportProtocol.HttpProtobuf;
        options.TimeoutMilliseconds = 2000;
        options.Headers = string.Empty;
        options.HttpClientFactory = () => new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false
        });
    }

    public static void MapLogging(WebApplication app)
    {
        var requests = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("CraftOS.Host.Requests");
        app.Use(async (context, next) =>
        {
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText switch
            {
                "/api/v1/system/info" => "/api/v1/system/info",
                "/health/live" => "/health/live",
                "/health/ready" => "/health/ready",
                _ => "other"
            };
            // An explicit root context prevents inheriting any framework activity,
            // including caller trace ID, sampling choice, tracestate or baggage.
            var traceRoot = new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded);
            using var span = Source.StartActivity(route, ActivityKind.Internal, traceRoot);
            var traceId = (span?.TraceId ?? traceRoot.TraceId).ToHexString();
            var start = Stopwatch.GetTimestamp();
            var statusCode = 500;
            try
            {
                await next(context);
                statusCode = context.Response.StatusCode;
            }
            finally
            {
                var elapsed = Stopwatch.GetElapsedTime(start);
                var tags = new TagList { { "http.route", route }, { "http.response.status_code", statusCode } };
                span?.SetTag("http.route", route);
                span?.SetTag("http.response.status_code", statusCode);
                if (statusCode >= 500) span?.SetStatus(ActivityStatusCode.Error);
                Requests.Add(1, tags);
                Duration.Record(elapsed.TotalSeconds, tags);
                Completed(requests, route, statusCode, elapsed.TotalMilliseconds, traceId);
            }
        });
    }

    [LoggerMessage(EventId = 1301, Level = LogLevel.Information,
        Message = "HTTP request completed: {Route} {StatusCode} in {DurationMs} ms; trace {TraceId}")]
    private static partial void Completed(ILogger logger, string route, int statusCode, double durationMs, string traceId);
}
