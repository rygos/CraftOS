using System.Globalization;
using CraftOS.Api;
using CraftOS.Context;
using CraftOS.Sales.Contracts.V1;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace CraftOS.Host;

internal sealed partial class LetterPrinter : IEstimatePrinter
{
    public byte[] Create(EstimateView estimate)
    {
        try
        {
            Configure();
            using var document = new PdfDocument();
            document.Info.Title = estimate.Notice;
            var brand = new XSolidBrush(XColor.FromArgb(16, 95, 82));
            var rule = new XPen(XColor.FromArgb(207, 220, 216), .7);
            var normal = Face(10);
            var label = Face(9, true);
            var amount = Face(10, true);
            var small = Face(9);
            var index = 0;
            var complete = false;
            while (!complete)
            {
                if (document.PageCount >= 32) throw ModuleException.Invalid();
                var sheet = document.AddPage();
                sheet.Size = PageSize.A4;
                using var canvas = XGraphics.FromPdfPage(sheet);
                canvas.DrawRectangle(brand, Left, 38, Width, 4);
                canvas.DrawString(estimate.Notice, Face(15, true), brand, Left, 58, XStringFormats.TopLeft);
                canvas.DrawString("Preisstand " + estimate.PriceDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                    small, Gray, Left + Width, 64, XStringFormats.TopRight);
                var y = Block(canvas, estimate.Title, Face(13, true), Ink, Left, 99, Width, 17, 7) + 22;
                if (index < estimate.Items.Length)
                {
                    canvas.DrawString("Pos.", label, Gray, Left, y, XStringFormats.TopLeft);
                    canvas.DrawString("Leistung", label, Gray, Left + 34, y, XStringFormats.TopLeft);
                    canvas.DrawString("Menge", label, Gray, 342, y, XStringFormats.TopRight);
                    canvas.DrawString("Betrag netto", label, Gray, Left + Width, y, XStringFormats.TopRight);
                    y += 20;
                    canvas.DrawLine(rule, Left, y, Left + Width, y);
                    while (index < estimate.Items.Length)
                    {
                        var item = estimate.Items[index];
                        var names = Wrap(canvas, normal, item.Name, 164).ToArray();
                        var quantity = Wrap(canvas, normal, item.Quantity.Replace('.', ',') + " " + item.Unit, 78).ToArray();
                        var height = 22 + Math.Max(names.Length, quantity.Length) * 14;
                        if (y + height > 747) break;
                        canvas.DrawString((index + 1).ToString(CultureInfo.InvariantCulture), normal, Gray,
                            Left, y + 10, XStringFormats.TopLeft);
                        for (var i = 0; i < names.Length; i++)
                            canvas.DrawString(names[i], normal, Ink, Left + 34, y + 10 + i * 14, XStringFormats.TopLeft);
                        for (var i = 0; i < quantity.Length; i++)
                            canvas.DrawString(quantity[i], normal, Ink, 342, y + 10 + i * 14, XStringFormats.TopRight);
                        canvas.DrawString(item.Net.Replace('.', ',') + " " + estimate.Currency, amount, Ink,
                            Left + Width, y + 10, XStringFormats.TopRight);
                        y += height;
                        canvas.DrawLine(rule, Left, y, Left + Width, y);
                        index++;
                    }
                }
                if (index == estimate.Items.Length && y + 164 <= 756)
                {
                    canvas.DrawString("Gesamt netto", Face(12, true), brand, Left, y + 18, XStringFormats.TopLeft);
                    canvas.DrawString(estimate.Net.Replace('.', ',') + " " + estimate.Currency, Face(12, true), brand,
                        Left + Width, y + 18, XStringFormats.TopRight);
                    canvas.DrawString("Annahmen", label, Ink, Left, y + 62, XStringFormats.TopLeft);
                    Block(canvas, string.Join('\n', estimate.Assumptions), small, Gray, Left, y + 82, Width, 13, 6);
                    complete = true;
                }
                canvas.DrawLine(rule, Left, 782, Left + Width, 782);
                canvas.DrawString("Unverbindlich", small, Gray, Left, 792, XStringFormats.TopLeft);
                canvas.DrawString("Seite " + document.PageCount.ToString(CultureInfo.InvariantCulture),
                    small, Gray, Left + Width, 792, XStringFormats.TopRight);
            }
            using var stream = new MemoryStream();
            document.Save(stream, false);
            return stream.ToArray();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            throw ModuleException.Unavailable();
        }
    }
}
