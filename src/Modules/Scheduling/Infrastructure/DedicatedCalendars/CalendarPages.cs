using System.Globalization;
using System.Text.Json;
using static CraftOS.Scheduling.CalendarWire;

namespace CraftOS.Scheduling;

internal static class CalendarPages
{
    internal static async Task<RemoteSlot[]> Read(string path, Func<string, CancellationToken, Task<JsonElement>> fetch,
        Func<JsonElement, RemoteSlot> convert, bool google, CancellationToken ct)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var cursors = new HashSet<string>(StringComparer.Ordinal);
        var slots = new List<RemoteSlot>();
        var next = path;
        for (var n = 0; n < 4; n++)
        {
            var body = await fetch(next, ct);
            var items = Property(body, google ? "items" : "value");
            if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() > 128 - slots.Count ||
                body.TryGetProperty("@odata.deltaLink", out _)) throw new ProviderFailure("incomplete");
            foreach (var row in items.EnumerateArray())
            {
                var slot = convert(row);
                if (!ids.Add(slot.Id)) throw new ProviderFailure("incomplete");
                slots.Add(slot);
            }
            if (!body.TryGetProperty(google ? "nextPageToken" : "@odata.nextLink", out var value)) return [.. slots];
            if (value.ValueKind != JsonValueKind.String || value.GetString() is not string cursor ||
                !Text(cursor, 4096) || !cursors.Add(cursor)) throw new ProviderFailure("incomplete");
            next = google ? path + "&pageToken=" + Uri.EscapeDataString(cursor) : GraphPage(path, cursor);
        }
        throw new ProviderFailure("incomplete");
    }

    // Preserve the returned query, including the opaque cursor. Never accept another origin, calendar or projection.
    internal static string GraphPage(string path, string link)
    {
        const string origin = "https://graph.microsoft.com";
        if (!link.StartsWith(origin + "/", StringComparison.Ordinal) || link.Any(c => c is '#' or '\\' || char.IsWhiteSpace(c)) ||
            !Uri.TryCreate(link, UriKind.Absolute, out var u) || !u.IsWellFormedOriginalString())
            throw new ProviderFailure("incomplete");
        var parts = link[origin.Length..].Split('?', 2);
        var expected = path.Split('?', 2);
        if (parts.Length != 2 || Uri.UnescapeDataString(parts[0]) != Uri.UnescapeDataString(expected[0]))
            throw new ProviderFailure("incomplete");

        var filters = expected[1].Split('&').Select(Uri.UnescapeDataString).ToHashSet(StringComparer.Ordinal);
        var cursor = false;
        foreach (var segment in parts[1].Split('&'))
        {
            var field = segment.Split('=', 2);
            if (field.Length != 2 || field[1].Length == 0) throw new ProviderFailure("incomplete");
            var name = Uri.UnescapeDataString(field[0]);
            var value = Uri.UnescapeDataString(field[1]);
            if (filters.Remove(name + "=" + value)) continue;
            if (cursor || !Text(value, 2048) || name switch
            {
                "$skip" => !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count <= 0,
                "$skiptoken" or "$skipToken" => false,
                _ => true
            }) throw new ProviderFailure("incomplete");
            cursor = true;
        }
        if (!cursor || filters.Count != 0) throw new ProviderFailure("incomplete");
        return link[origin.Length..];
    }
}
