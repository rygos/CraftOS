using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;

namespace CraftOS.Host;

internal sealed class LocalDocumentProcessor(IConfiguration configuration) : IDocumentProcessor
{
    private readonly string? path = configuration["CRAFTOS_DOCUMENT_PROCESSOR_SOCKET"];

    public async Task<ProcessedDocument> Process(string format, byte[] content, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) throw ModuleException.Unavailable();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), limit.Token);
            await using var stream = new NetworkStream(socket);
            var header = new byte[5];
            header[0] = (byte)(format switch
            {
                "odt" => 'O', "png" => 'P', "pdf" => 'D',
                "zugferd" => 'Z', "extract" => 'X', _ => throw ModuleException.Invalid()
            });
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(1), content.Length);
            await stream.WriteAsync(header, limit.Token);
            await stream.WriteAsync(content, limit.Token);
            await stream.ReadExactlyAsync(header.AsMemory(0, 4), limit.Token);
            var length = BinaryPrimitives.ReadInt32BigEndian(header);
            var maximum = format switch { "zugferd" => 4194304, "extract" => 786432, _ => 262144 };
            if (length < 2 || length > maximum) throw ModuleException.Unavailable();
            var response = new byte[length];
            await stream.ReadExactlyAsync(response, limit.Token);
            return JsonSerializer.Deserialize<ProcessedDocument>(response, JsonSerializerOptions.Web)
                ?? throw ModuleException.Unavailable();
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is IOException or SocketException
            or OperationCanceledException or ArgumentException or NotSupportedException or JsonException)
        {
            throw ModuleException.Unavailable();
        }
    }
}
