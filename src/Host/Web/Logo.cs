using CraftOS.Context;
using PdfSharp.Drawing;

namespace CraftOS.Host;

internal sealed partial class LetterPrinter
{
    // Only normalized RGB pixels reach the renderer. The original upload stays in the browser.
    private static XImage? Logo(string? pixels)
    {
        if (pixels is null) return null;
        const int width = 240, height = 96, stride = width * 3, size = height * stride;
        var source = Convert.FromBase64String(pixels);
        if (source.Length != size) throw ModuleException.Invalid();
        using var buffer = new MemoryStream(54 + size);
        using var writer = new BinaryWriter(buffer);
        writer.Write("BM"u8);
        writer.Write(54 + size);
        writer.Write(0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(width);
        writer.Write(height);
        writer.Write((ushort)1);
        writer.Write((ushort)24);
        writer.Write(0);
        writer.Write(size);
        writer.Write(2835);
        writer.Write(2835);
        writer.Write(0);
        writer.Write(0);
        for (var y = height - 1; y >= 0; y--)
            for (var i = y * stride; i < (y + 1) * stride; i += 3)
            {
                writer.Write(source[i + 2]);
                writer.Write(source[i + 1]);
                writer.Write(source[i]);
            }
        writer.Flush();
        buffer.Position = 0;
        return XImage.FromStream(buffer);
    }

    private static XColor Accent(string color) => color switch
    {
        "teal" => XColor.FromArgb(16, 95, 82), "brick" => XColor.FromArgb(146, 55, 39),
        "blue" => XColor.FromArgb(28, 72, 131), "graphite" => XColor.FromArgb(58, 65, 72),
        _ => throw ModuleException.Invalid()
    };
}
