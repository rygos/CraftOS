using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CraftOS.Scheduling;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class RegionalIpcTests
{
    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static uint Self(string field) => uint.Parse(File.ReadLines("/proc/self/status")
        .Single(row => row.StartsWith(field + ":", StringComparison.Ordinal))
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)[1], System.Globalization.CultureInfo.InvariantCulture);
    private static RegionalPeer Peer => new(Environment.ProcessId, Self("Uid"), Self("Gid"));

    private static string Vectors()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "tests", "project", "routing_ipc_vectors.json");
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new FileNotFoundException("Missing checked-in regional wire vectors");
    }

    private static async Task Send(Socket socket, byte[] bytes, CancellationToken ct)
    {
        for (int position = 0; position < bytes.Length;)
        {
            int count = await socket.SendAsync(bytes.AsMemory(position), SocketFlags.None, ct);
            if (count == 0) throw new IOException("Short synthetic send.");
            position += count;
        }
    }

    private static byte[] Frame(byte[] body)
    {
        byte[] frame = new byte[4 + body.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame, body.Length);
        body.CopyTo(frame, 4);
        return frame;
    }

    private static async Task<byte[]> Receive(Socket socket, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[256];
        while (true)
        {
            int count = await socket.ReceiveAsync(chunk.AsMemory(), SocketFlags.None, ct);
            if (count == 0) return buffer.ToArray();
            Assert.True(buffer.Length + count <= RegionalIpc.MaxFrame + 4);
            buffer.Write(chunk, 0, count);
        }
    }

    private static async Task<RegionalReply> Exchange(JsonElement request, byte[] response, CancellationToken ct,
        bool append = false, bool hold = false, byte[]? frameOverride = null, bool slow = false)
    {
        // Per-test isolated synthetic sockets only; no runtime listener or real paths.
        string directory = Directory.CreateTempSubdirectory("craftos-ipc-").FullName;
        try
        {
            string path = Path.Combine(directory, "wire");
            var address = new UnixDomainSocketEndPoint(path);
            using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(address);
            listener.Listen(1);
            using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await client.ConnectAsync(address, ct);
            using var server = await listener.AcceptAsync(ct);

            async Task Reply()
            {
                var received = await Receive(server, ct);
                Assert.True(received.Length >= 4);
                Assert.Equal(received.Length - 4, BinaryPrimitives.ReadInt32BigEndian(received));
                Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Encoding.UTF8.GetString(received.AsSpan(4))),
                    JsonNode.Parse(request.GetRawText())));
                var outgoing = frameOverride ?? (append ? [.. Frame(response), 1] : Frame(response));
                if (slow)
                {
                    // A continuous partial response must not extend the single deadline.
                    try
                    {
                        foreach (byte value in outgoing)
                        {
                            await Send(server, [value], ct);
                            await Task.Delay(TimeSpan.FromMilliseconds(75), ct);
                        }
                    }
                    catch (SocketException) { return; }
                    catch (IOException) { return; }
                    throw new InvalidOperationException("Synthetic slow stream unexpectedly completed.");
                }
                await Send(server, outgoing, ct);
                if (hold)
                {
                    // Client must time out instead of accepting a response without EOF.
                    Assert.Empty(await Receive(server, ct));
                }
                else
                {
                    try { server.Shutdown(SocketShutdown.Send); }
                    catch (SocketException) when (frameOverride is not null) { }
                }
            }
            var task = Reply();
            string op = request.GetProperty("op").GetString()!;
            var generation = request.TryGetProperty("generation", out var handle)
                ? handle.Deserialize<RegionGeneration>(Wire)! : null;
            RegionalReply result = op switch
            {
                "status" => await RegionalIpc.Status(client, Peer, ct),
                "lookup" => await RegionalIpc.Lookup(client, Peer, generation!,
                    request.GetProperty("address").Deserialize<RegionalAddress>(Wire)!, ct),
                "matrix" => await RegionalIpc.Matrix(client, Peer, generation!,
                    request.GetProperty("addresses").Deserialize<RegionalAddress[]>(Wire)!, ct),
                _ => throw new InvalidOperationException()
            };
            await task;
            return result;
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task SharedWireVectorsRoundTripThroughRealUnixStreams()
    {
        using var vectors = JsonDocument.Parse(Vectors());
        var ct = TestContext.Current.CancellationToken;
        foreach (var vector in vectors.RootElement.EnumerateArray())
        {
            var expected = vector.GetProperty("response");
            var actual = await Exchange(vector.GetProperty("request"), Encoding.UTF8.GetBytes(expected.GetRawText()), ct);
            Assert.Equal(expected.GetProperty("state").GetString(), actual.State);
            Assert.Equal(expected.TryGetProperty("generation", out var generation)
                ? generation.Deserialize<RegionGeneration>(Wire) : null, actual.Generation);
            Assert.Equal(expected.TryGetProperty("source", out var source)
                ? source.Deserialize<RegionAttribution>(Wire) : null, actual.Source);
            if (expected.TryGetProperty("deciseconds", out var values))
            {
                Assert.NotNull(actual.Deciseconds);
                var rows = values.Deserialize<int?[][]>()!;
                Assert.Equal(rows.Length, actual.Deciseconds.Length);
                for (int i = 0; i < rows.Length; i++) Assert.Equal(rows[i], actual.Deciseconds[i]);
            }
            else Assert.Null(actual.Deciseconds);
        }
    }

    [Fact]
    public void InvalidResponsesDoNotExposeGenerationOrMatrix()
    {
        using var vectors = JsonDocument.Parse(Vectors());
        var vector = vectors.RootElement[4];
        var request = vector.GetProperty("request");
        var generation = request.GetProperty("generation").Deserialize<RegionGeneration>(Wire)!;
        var addresses = request.GetProperty("addresses").Deserialize<RegionalAddress[]>(Wire)!;
        var valid = JsonNode.Parse(vector.GetProperty("response").GetRawText())!.ToJsonString();
        foreach (var invalid in new[]
        {
            valid.Replace("1931", "1931.0", StringComparison.Ordinal),
            valid.Replace("1931", "193e1", StringComparison.Ordinal),
            valid.Replace("1931", "864001", StringComparison.Ordinal),
            valid.Replace("1931", "-1", StringComparison.Ordinal),
            valid.Replace("[[0,1931]", "[[1,1931]", StringComparison.Ordinal),
            valid.Replace("[7203,0]", "[7203,null]", StringComparison.Ordinal),
            valid.Replace("[7203,0]", "[7203]", StringComparison.Ordinal),
            valid.Replace(generation.Instance, new string('d', 32), StringComparison.Ordinal),
            valid.Replace("\"v\":1", "\"v\":1,\"v\":1", StringComparison.Ordinal),
            valid.Replace("\"v\":1", "\"v\":1,\"\\u0076\":1", StringComparison.Ordinal),
            valid.Replace("\"v\":1", "\"v\":1,\"path\":\"/tmp\"", StringComparison.Ordinal),
            valid.Replace("\"op\":\"matrix\"", "\"op\":\"lookup\"", StringComparison.Ordinal),
            valid.Replace("\"state\":\"complete\"", "\"state\":\"stale\"", StringComparison.Ordinal)
        })
        {
            Assert.NotEqual(valid, invalid);
            var result = RegionalIpc.Decode(Encoding.UTF8.GetBytes(invalid), "matrix", generation, addresses);
            Assert.Equal("invalid", result.State);
            Assert.Null(result.Generation);
            Assert.Null(result.Deciseconds);
        }
    }

    [Fact]
    public async Task CancellationIsNotAUsableReply()
    {
        string directory = Directory.CreateTempSubdirectory("craftos-ipc-").FullName;
        try
        {
            var endpoint = new UnixDomainSocketEndPoint(Path.Combine(directory, "wire"));
            using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(endpoint);
            listener.Listen(1);
            using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            var ct = TestContext.Current.CancellationToken;
            await client.ConnectAsync(endpoint, ct);
            using var server = await listener.AcceptAsync(ct);
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var pending = RegionalIpc.Status(client, Peer, cancellation.Token);
            Assert.NotEmpty(await Receive(server, ct));
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task MalformedTransportFramesAndSlowDripFailClosed()
    {
        using var vectors = JsonDocument.Parse(Vectors());
        var vector = vectors.RootElement[0];
        var request = vector.GetProperty("request");
        var bytes = Encoding.UTF8.GetBytes(vector.GetProperty("response").GetRawText());
        var ct = TestContext.Current.CancellationToken;
        foreach (byte[] malformed in new byte[][]
        {
            [0, 0, 0], [0, 0, 0, 0], [0, 0, 64, 1], [255, 255, 255, 255], Frame(bytes)[..^1]
        })
        {
            var result = await Exchange(request, bytes, ct, frameOverride: malformed);
            Assert.Equal("invalid", result.State);
            Assert.Null(result.Generation);
        }
        var start = Stopwatch.GetTimestamp();
        var slow = await Exchange(request, bytes, ct, slow: true);
        Assert.True(Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(6),
            "A slow stream must not renew the absolute transport deadline.");
        Assert.Equal("unavailable", slow.State);
        Assert.Null(slow.Generation);
    }

    [Fact]
    public async Task ExtraFrameAndMissingEofFailClosed()
    {
        using var vectors = JsonDocument.Parse(Vectors());
        var vector = vectors.RootElement[0];
        var request = vector.GetProperty("request");
        var bytes = Encoding.UTF8.GetBytes(vector.GetProperty("response").GetRawText());
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal("invalid", (await Exchange(request, bytes, ct, append: true)).State);
        Assert.Equal("unavailable", (await Exchange(request, bytes, ct, hold: true)).State);
    }
}
