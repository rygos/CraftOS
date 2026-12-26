using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CraftOS.Scheduling;

// Untrusted wire data only. RegionalClient owns authorization and publication.
internal sealed record RegionGeneration(string Profile, string ManifestSha256, string Instance);
internal sealed record RegionalAddress(string Postcode, string City, string Street, string HouseNumber);
internal sealed record RegionAttribution(string Name, string Version, string License);
internal sealed record RegionalReply(string State, RegionGeneration? Generation = null,
    RegionAttribution? Source = null, int?[][]? Deciseconds = null);

internal static class RegionalIpc
{
    internal const int MaxFrame = 16 * 1024;
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(3);
    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false, MaxDepth = 5 };

    private static bool Pattern(string? value, string pattern) => value is not null &&
        Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant);

    internal static bool Valid(RegionGeneration? value) => value is not null &&
        Pattern(value.Profile, @"\A[a-z0-9][a-z0-9-]{0,62}[a-z0-9]\z") &&
        Pattern(value.ManifestSha256, @"\A[0-9a-f]{64}\z") &&
        Pattern(value.Instance, @"\A[0-9a-f]{32}\z");

    private static bool Field(string? value, int maximum)
    {
        if (string.IsNullOrEmpty(value) || value.Length > maximum * 2 ||
            value != value.Trim()) return false;
        int count = 0;
        var span = value.AsSpan();
        while (!span.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(span, out var rune, out var consumed) != OperationStatus.Done ||
                Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned ||
                ++count > maximum) return false;
            span = span[consumed..];
        }
        return value.IsNormalized(NormalizationForm.FormC);
    }

    internal static bool Valid(RegionalAddress? value) => value is not null &&
        Field(value.Postcode, 12) && Field(value.City, 120) && Field(value.Street, 120) &&
        Field(value.HouseNumber, 16);

    internal static Task<RegionalReply> Status(Socket socket, RegionalPeer peer, CancellationToken ct) =>
        Exchange(socket, peer, "status", null, [], ct);

    internal static Task<RegionalReply> Lookup(Socket socket, RegionalPeer peer, RegionGeneration generation, RegionalAddress address,
        CancellationToken ct) => Exchange(socket, peer, "lookup", generation, [address], ct);

    internal static Task<RegionalReply> Matrix(Socket socket, RegionalPeer peer, RegionGeneration generation,
        IReadOnlyList<RegionalAddress> addresses, CancellationToken ct) =>
        Exchange(socket, peer, "matrix", generation, addresses.Count is >= 2 and <= 6 ? addresses.ToArray() : [], ct);

    private static byte[]? Encode(string op, RegionGeneration? generation, RegionalAddress[] addresses)
    {
        object value;
        if (op == "status" && generation is null && addresses.Length == 0) value = new { v = 1, op };
        else if (!Valid(generation) || addresses.Any(a => !Valid(a))) return null;
        else if (op == "lookup" && addresses.Length == 1) value = new { v = 1, op, generation, address = addresses[0] };
        else if (op == "matrix" && addresses.Length is >= 2 and <= 6) value = new { v = 1, op, generation, addresses };
        else return null;
        var raw = JsonSerializer.SerializeToUtf8Bytes(value, Wire);
        return raw.Length is > 0 and <= MaxFrame ? raw : null;
    }

    private static bool Fields(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object) return false;
        var expected = new HashSet<string>(names, StringComparer.Ordinal);
        return value.EnumerateObject().All(p => expected.Remove(p.Name)) && expected.Count == 0;
    }

    private static string? String(JsonElement value, string key) =>
        value.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;

    private static RegionGeneration? Generation(JsonElement value)
    {
        if (!Fields(value, "profile", "manifestSha256", "instance")) return null;
        var generation = new RegionGeneration(String(value, "profile") ?? "", String(value, "manifestSha256") ?? "",
            String(value, "instance") ?? "");
        return Valid(generation) ? generation : null;
    }

    private static RegionalReply Invalid() => new("invalid");

    internal static RegionalReply Decode(ReadOnlyMemory<byte> raw, string op, RegionGeneration? expected,
        RegionalAddress[] addresses)
    {
        if (raw.Length is < 1 or > MaxFrame || op is not ("status" or "lookup" or "matrix")) return Invalid();
        try
        {
            // Validate UTF-8 before parsing even if an offending string is not accessed.
            _ = new UTF8Encoding(false, true).GetCharCount(raw.Span);
            using var json = JsonDocument.Parse(raw, Strict);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("v", out var version) || version.GetRawText() != "1" ||
                String(root, "op") != op) return Invalid();
            var state = String(root, "state");
            if (state is "unavailable" or "invalid" or "stale")
                return Fields(root, "v", "op", "state") && (op != "status" || state == "unavailable")
                    ? new(state) : Invalid();
            if (state is not ("complete" or "missing" or "ambiguous") ||
                !root.TryGetProperty("generation", out var generationNode) ||
                Generation(generationNode) is not { } generation) return Invalid();
            if (op == "status")
            {
                if (state != "complete" || !Fields(root, "v", "op", "state", "generation", "source") ||
                    !Fields(root.GetProperty("source"), "name", "version", "license")) return Invalid();
                var source = root.GetProperty("source");
                var name = String(source, "name");
                var date = String(source, "version");
                var license = String(source, "license");
                if (!Field(name, 120) || date is null || date.Length != 10 ||
                    !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out _) || license is not ("ODbL-1.0" or "synthetic")) return Invalid();
                return new(state, generation, new(name!, date, license));
            }
            if (op is not ("lookup" or "matrix") || expected != generation) return Invalid();
            if (op == "lookup" || state != "complete")
                return Fields(root, "v", "op", "state", "generation") ? new(state, generation) : Invalid();

            if (!Fields(root, "v", "op", "state", "generation", "deciseconds") ||
                root.GetProperty("deciseconds").ValueKind != JsonValueKind.Array) return Invalid();
            var matrix = root.GetProperty("deciseconds");
            if (matrix.GetArrayLength() != addresses.Length || addresses.Length is < 2 or > 6) return Invalid();
            int?[][] rows = new int?[addresses.Length][];
            for (int i = 0; i < addresses.Length; i++)
            {
                var row = matrix[i];
                if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != addresses.Length) return Invalid();
                rows[i] = new int?[addresses.Length];
                for (int j = 0; j < addresses.Length; j++)
                {
                    var cell = row[j];
                    bool same = i == j || addresses[i] == addresses[j];
                    if (cell.ValueKind == JsonValueKind.Null && !same) continue;
                    if (cell.ValueKind != JsonValueKind.Number ||
                        !Pattern(cell.GetRawText(), @"\A(?:0|[1-9][0-9]{0,5})\z") ||
                        !cell.TryGetInt32(out int value) || value > 864000 || (same && value != 0)) return Invalid();
                    rows[i][j] = value;
                }
            }
            return new("complete", generation, Deciseconds: rows);
        }
        catch (JsonException) { return Invalid(); }
        catch (DecoderFallbackException) { return Invalid(); }
        catch (InvalidOperationException) { return Invalid(); }
        catch (ArgumentException) { return Invalid(); }
    }

    private static async Task<RegionalReply> Exchange(Socket socket, RegionalPeer peer, string op, RegionGeneration? generation,
        RegionalAddress[] addresses, CancellationToken ct)
    {
        using (socket)
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            var start = Stopwatch.GetTimestamp();
            deadline.CancelAfter(Deadline);
            try
            {
                ct.ThrowIfCancellationRequested();
                if (!peer.Authenticate(socket)) return new("unavailable");
                var raw = Encode(op, generation, addresses);
                if (raw is null) return Invalid();
                byte[] frame = new byte[4 + raw.Length];
                BinaryPrimitives.WriteInt32BigEndian(frame, raw.Length);
                raw.CopyTo(frame, 4);
                for (int sent = 0; sent < frame.Length;)
                {
                    int count = await socket.SendAsync(frame.AsMemory(sent), SocketFlags.None, deadline.Token);
                    if (count == 0) return new("unavailable");
                    sent += count;
                }
                socket.Shutdown(SocketShutdown.Send);
                var header = new byte[4];
                if (!await ReadExactly(socket, peer, header, deadline.Token)) return Invalid();
                int size = BinaryPrimitives.ReadInt32BigEndian(header);
                if (size is < 1 or > MaxFrame) return Invalid();
                raw = new byte[size];
                if (!await ReadExactly(socket, peer, raw, deadline.Token) ||
                    await peer.Read(socket, header, 0, deadline.Token) != 0)
                    return Invalid();
                var result = Decode(raw, op, generation, addresses);
                ct.ThrowIfCancellationRequested();
                return deadline.IsCancellationRequested || Stopwatch.GetElapsedTime(start) >= Deadline
                    ? new("unavailable") : result;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new("unavailable"); }
            catch (Exception e) when (e is SocketException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                ct.ThrowIfCancellationRequested();
                return new("unavailable");
            }
            catch (ObjectDisposedException) { ct.ThrowIfCancellationRequested(); return new("unavailable"); }
        }
    }

    private static async Task<bool> ReadExactly(Socket socket, RegionalPeer peer, byte[] raw, CancellationToken ct)
    {
        int offset = 0;
        while (offset < raw.Length)
        {
            int read = await peer.Read(socket, raw, offset, ct);
            if (read == 0) return false;
            offset += read;
        }
        return true;
    }
}
