using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using CraftOS.Documents;
using CraftOS.Documents.Contracts.V1;

namespace CraftOS.Host;

internal sealed class ClamScanner(IConfiguration configuration, IHostEnvironment environment) : IUploadScanner
{
    private readonly string? path = configuration["CRAFTOS_CLAMD_SOCKET"];
    private readonly bool fixture = environment.IsDevelopment() && !string.IsNullOrEmpty(configuration["CRAFTOS_DEV_ACCOUNTS"])
        && configuration["CRAFTOS_CLAMD_FIXTURE"] == "synthetic-hsb";

    public async Task<ScanOutcome> Check(byte[] content, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return ScanOutcome.Unavailable;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            var endpoint = new UnixDomainSocketEndPoint(path);
            var version = await Exchange(endpoint, null, limit.Token);
            // The disposable integration daemon loads only a benign, local hash database and reports no CVD serial.
            var testVersion = fixture && version.StartsWith("ClamAV ", StringComparison.Ordinal) && !version.Contains('/');
            if (!testVersion && !ClamDefinitions.Current(version, DateTime.UtcNow)) return ScanOutcome.Unavailable;
            var result = await Exchange(endpoint, content, limit.Token);
            return result switch
            {
                "stream: OK" => ScanOutcome.Clean,
                _ when result.StartsWith("stream: ", StringComparison.Ordinal) &&
                    result.EndsWith(" FOUND", StringComparison.Ordinal) => ScanOutcome.Rejected,
                _ => ScanOutcome.Unavailable
            };
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is IOException or SocketException
            or OperationCanceledException or ArgumentException or NotSupportedException)
        {
            return ScanOutcome.Unavailable;
        }
    }

    private static async Task<string> Exchange(UnixDomainSocketEndPoint endpoint, byte[]? content, CancellationToken ct)
    {
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await socket.ConnectAsync(endpoint, ct);
        await using var stream = new NetworkStream(socket);
        if (content is null) await stream.WriteAsync("zVERSION\0"u8.ToArray(), ct);
        else
        {
            await stream.WriteAsync("zINSTREAM\0"u8.ToArray(), ct);
            var size = new byte[4];
            for (var start = 0; start < content.Length; start += 65536)
            {
                var count = Math.Min(65536, content.Length - start);
                BinaryPrimitives.WriteInt32BigEndian(size, count);
                await stream.WriteAsync(size, ct);
                await stream.WriteAsync(content.AsMemory(start, count), ct);
            }
            await stream.WriteAsync(new byte[4], ct);
        }
        var response = new byte[1024];
        var offset = 0;
        while (offset < response.Length)
        {
            var count = await stream.ReadAsync(response.AsMemory(offset), ct);
            if (count == 0) break;
            offset += count;
            var end = Array.IndexOf(response, (byte)0, 0, offset);
            if (end >= 0) return end == offset - 1 ? Encoding.ASCII.GetString(response, 0, end) : "";
        }
        return "";
    }
}
