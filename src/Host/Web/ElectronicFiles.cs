using System.Text.Json;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;
using PdfSharp.Pdf;

namespace CraftOS.Host;

internal sealed class ElectronicFiles(IUploadScanner scanner, IDocumentProcessor processor) : IElectronicFiles
{
    public async Task<byte[]> Pack(byte[] pdf, byte[] xml, CancellationToken ct)
    {
        using var color = typeof(PdfDocument).Assembly.GetManifestResourceStream("PdfSharp.Resources.sRGB2014.icc")
            ?? throw ModuleException.Unavailable();
        using var buffer = new MemoryStream();
        await color.CopyToAsync(buffer, ct);
        var packet = JsonSerializer.SerializeToUtf8Bytes(new { pdf, xml, icc = buffer.ToArray() });
        if (packet.Length > 4194304) throw ModuleException.Invalid();
        var result = await processor.Process("zugferd", packet, ct);
        var bytes = Decode(result, "packed", 3000000);
        if (!bytes.AsSpan().StartsWith("%PDF-"u8)) throw ModuleException.Unavailable();
        return bytes;
    }

    public async Task<byte[]?> Inspect(string format, byte[] original, CancellationToken ct)
    {
        switch (await scanner.Check(original, ct))
        {
            case ScanOutcome.Clean: break;
            case ScanOutcome.Rejected: throw ModuleException.Invalid();
            default: throw ModuleException.Unavailable();
        }
        if (format == "ubl") return original;
        var result = await processor.Process("extract", original, ct);
        return result.State == "rejected" ? null : Decode(result, "extracted", 524288);
    }

    private static byte[] Decode(ProcessedDocument response, string state, int limit)
    {
        if (response.State != state || string.IsNullOrEmpty(response.Text)) throw ModuleException.Unavailable();
        try
        {
            var bytes = Convert.FromBase64String(response.Text);
            return bytes.Length >= 8 && bytes.Length <= limit ? bytes : throw ModuleException.Unavailable();
        }
        catch (FormatException) { throw ModuleException.Unavailable(); }
    }
}
