using System.Globalization;
using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace CraftOS.Host;

internal sealed partial class LetterPrinter : IPdfPrinter
{
    private sealed class Fonts(string directory) : IFontResolver
    {
        private readonly byte[] regular = File.ReadAllBytes(Path.Combine(directory, "DejaVuSans.ttf"));
        private readonly byte[] bold = File.ReadAllBytes(Path.Combine(directory, "DejaVuSans-Bold.ttf"));

        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) =>
            familyName == "CraftOS Sans" && !isItalic ? new FontResolverInfo(isBold ? "Bold" : "Regular") : null;

        public byte[]? GetFont(string faceName) => faceName switch
        {
            "Regular" => regular, "Bold" => bold, _ => null
        };
    }

    private static readonly object FontLock = new();
    private const double Left = 56;
    private const double Width = 483;
    private static readonly XBrush Ink = new XSolidBrush(XColor.FromArgb(29, 41, 46));
    private static readonly XBrush Gray = new XSolidBrush(XColor.FromArgb(74, 88, 98));

    private static void Configure()
    {
        lock (FontLock)
        {
            if (GlobalFontSettings.FontResolver != null) return;
            var directory = new[] { "/usr/share/fonts/truetype/dejavu", "/usr/share/fonts/TTF" }
                .FirstOrDefault(d => File.Exists(Path.Combine(d, "DejaVuSans.ttf")) &&
                    File.Exists(Path.Combine(d, "DejaVuSans-Bold.ttf")));
            if (directory == null) throw ModuleException.Unavailable();
            GlobalFontSettings.FontResolver = new Fonts(directory);
        }
    }

    private static PdfDocument NewDocument()
    {
        Configure();
        var document = new PdfDocument();
        // PDFsharp 6.2.4 omits the zlib trailer on compressed streams. Keep exports readable by strict parsers.
        document.Options.NoCompression = true;
        document.Options.CompressContentStreams = false;
        return document;
    }

    private static byte[] WriteDocument(PdfDocument document)
    {
        // Embedded bitmaps are compressed even with NoCompression set on the document.
        foreach (var item in document.Internals.GetAllObjects().OfType<PdfDictionary>())
        {
            if (item.Elements.GetName("/Subtype") == "/Image" && item.Elements.ContainsKey("/Filter") &&
                item.Stream?.TryUncompress() != true)
                throw ModuleException.Unavailable();
        }
        using var stream = new MemoryStream();
        document.Save(stream, false);
        return stream.ToArray();
    }

    private static XFont Face(double size, bool bold = false) => new("CraftOS Sans", size,
        bold ? XFontStyleEx.Bold : XFontStyleEx.Regular, XPdfFontOptions.UnicodeDefault);

    private static bool Supported(char c) => c is >= ' ' and <= '~' or >= '\u00a0' and <= '\u017f'
        or '€' or '–' or '—' or '‚' or '‘' or '’' or '„' or '“' or '”' or '…' or '•' or '→';

    private static IEnumerable<string> Wrap(XGraphics graphics, XFont face, string value, double limit)
    {
        foreach (var paragraph in value.Replace("\r\n", "\n").Normalize().Split('\n'))
        {
            if (!paragraph.All(Supported)) throw ModuleException.Invalid();
            var line = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var next = line.Length == 0 ? word : line + " " + word;
                if (graphics.MeasureString(next, face).Width <= limit)
                {
                    line = next;
                    continue;
                }
                if (line.Length > 0) yield return line;
                line = "";
                foreach (var current in word)
                {
                    if (graphics.MeasureString(line + current, face).Width > limit)
                    {
                        yield return line;
                        line = "";
                    }
                    line += current;
                }
            }
            yield return line;
        }
    }

    private static double Block(XGraphics canvas, string text, XFont font, XBrush brush, double left,
        double top, double width, double step, int maximum)
    {
        var lines = Wrap(canvas, font, text, width).Take(maximum + 1).ToArray();
        if (lines.Length > maximum) throw ModuleException.Invalid();
        foreach (var line in lines)
        {
            if (line.Length > 0) canvas.DrawString(line, font, brush, left, top, XStringFormats.TopLeft);
            top += step;
        }
        return top;
    }

    public byte[] Create(PrintedPage page)
    {
        try
        {
            using var document = NewDocument();
            document.Info.Title = page.Subject;
            var accent = Accent(page.Color);
            using var logo = Logo(page.Logo);
            var brand = new XSolidBrush(accent);
            var text = Face(11);
            var small = Face(9);
            using var measure = XGraphics.CreateMeasureContext(new XSize(595, 842),
                XGraphicsUnit.Point, XPageDirection.Downwards);
            using var lines = Wrap(measure, text, page.Content, Width).GetEnumerator();
            var more = lines.MoveNext();
            for (var index = 1; more; index++)
            {
                if (index > 12) throw ModuleException.Invalid();
                var sheet = document.AddPage();
                sheet.Size = PageSize.A4;
                using var canvas = XGraphics.FromPdfPage(sheet);
                canvas.DrawRectangle(brand, Left, 38, Width, 4);
                if (logo != null) canvas.DrawImage(logo, Left, 50, 100, 40);
                var brandEnd = Block(canvas, page.Brand, Face(16, true), brand, Left, logo is null ? 58 : 94, 214, 21, 4);
                var heading = Block(canvas, page.Company, Face(10, true), Ink, 295, 59, 244, 14, 4);
                var header = page.Header.Split('\n');
                if (header.Length > 1 && header[0] == page.Company) header = header[1..];
                var headerEnd = Block(canvas, string.Join('\n', header), small, Gray, 295, heading + 3, 244, 12, 12);
                var top = Math.Max(brandEnd, headerEnd) + 32;
                if (index == 1)
                {
                    var date = page.Date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
                    canvas.DrawString(date, Face(10), Ink, Left + Width, top, XStringFormats.TopRight);
                    top = Block(canvas, page.Recipient, text, Ink, Left, top, 340, 16, 10) + 28;
                    top = Block(canvas, page.Subject, Face(15, true), brand, Left, top, Width, 21, 5) + 22;
                }
                while (more && top <= 754)
                {
                    if (lines.Current.Length > 0)
                        canvas.DrawString(lines.Current, text, Ink, Left, top, XStringFormats.TopLeft);
                    top += 17;
                    more = lines.MoveNext();
                }
                canvas.DrawLine(new XPen(accent, .7), Left, 782, Left + Width, 782);
                canvas.DrawString("Seite " + index.ToString(CultureInfo.InvariantCulture), small, Gray,
                    Left + Width, 792, XStringFormats.TopRight);
            }
            if (document.PageCount == 0) throw ModuleException.Invalid();
            return WriteDocument(document);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw ModuleException.Unavailable();
        }
    }
}
