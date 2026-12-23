using System.Net;
using System.Text.Json;

namespace CraftOS.Scheduling;

internal sealed class OsrmTable
{
    // Only the loopback listener in the shared network namespace. No proxy, redirects, cookies or trace headers.
    private static readonly HttpClient Client = CreateClient();
    internal static readonly OsrmTable Local = new(Client, TimeSpan.FromSeconds(2));
    private readonly HttpClient client;
    private readonly TimeSpan timeout;

    internal static HttpClient CreateClient() => new(new SocketsHttpHandler
    {
        UseProxy = false, AllowAutoRedirect = false, UseCookies = false, ActivityHeadersPropagator = null,
        ConnectTimeout = TimeSpan.FromSeconds(1), MaxConnectionsPerServer = 4, MaxResponseHeadersLength = 8
    }) { MaxResponseContentBufferSize = 4096 };

    internal OsrmTable(HttpClient client, TimeSpan timeout)
    {
        this.client = client;
        this.timeout = timeout;
    }

    internal async Task<MatrixReply> Read(IReadOnlyList<Guid> keys, OsmPoint[] points, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        var locations = string.Join(';', points.Select(p => p.Pair));
        var radiuses = string.Join(';', points.Select(_ => "60"));
        var url = $"http://127.0.0.1:5318/table/v1/driving/{locations}" +
                  $"?annotations=duration&radiuses={radiuses}&skip_waypoints=true&generate_hints=false";
        try
        {
            using var response = await client.GetAsync(url, deadline.Token);
            if (response.StatusCode != HttpStatusCode.OK ||
                response.Content.Headers.ContentType?.MediaType != "application/json")
                return new(MatrixState.Unavailable);
            var bytes = await response.Content.ReadAsByteArrayAsync(deadline.Token);
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false, MaxDepth = 5
            });
            deadline.Token.ThrowIfCancellationRequested();
            return Parse(json.RootElement, keys, points);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(MatrixState.Unavailable);
        }
        catch (HttpRequestException) { return new(MatrixState.Unavailable); }
        catch (JsonException) { return new(MatrixState.Invalid); }
    }

    private static MatrixReply Parse(JsonElement body, IReadOnlyList<Guid> keys, OsmPoint[] points)
    {
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("code", out var code) ||
            code.ValueKind != JsonValueKind.String || code.GetString() != "Ok") return new(MatrixState.Invalid);
        if (body.TryGetProperty("fallback_speed_cells", out _)) return new(MatrixState.Estimated);
        if (!body.TryGetProperty("durations", out var rows) || rows.ValueKind != JsonValueKind.Array ||
            rows.GetArrayLength() != keys.Count) return new(MatrixState.Invalid);

        var legs = new List<TravelLeg>();
        for (int i = 0; i < keys.Count; i++)
        {
            var row = rows[i];
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != keys.Count)
                return new(MatrixState.Invalid);
            for (int j = 0; j < keys.Count; j++)
            {
                var cell = row[j];
                if (cell.ValueKind == JsonValueKind.Null && points[i] != points[j])
                {
                    legs.Add(new(keys[i], keys[j], LegKind.Unreachable));
                    continue;
                }

                // Preserve OSRM's deciseconds exactly. Never accept a fabricated zero between different places.
                if (cell.ValueKind != JsonValueKind.Number || cell.GetRawText().Length > 7 ||
                    cell.GetRawText().Contains('e', StringComparison.OrdinalIgnoreCase) ||
                    !cell.TryGetDecimal(out var seconds) ||
                    seconds is < 0 or > 86400 || seconds != decimal.Round(seconds, 1) ||
                    (seconds == 0) != (points[i] == points[j])) return new(MatrixState.Invalid);
                if (i != j) legs.Add(new(keys[i], keys[j], LegKind.Available,
                    TimeSpan.FromTicks((long)(seconds * TimeSpan.TicksPerSecond))));
            }
        }
        return new(MatrixState.Complete, legs);
    }
}
