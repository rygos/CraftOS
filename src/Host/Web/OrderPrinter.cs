using System.Globalization;
using CraftOS.Context;
using CraftOS.Projects.Contracts.V1;
using PdfSharp;
using PdfSharp.Drawing;

namespace CraftOS.Host;

internal sealed partial class LetterPrinter : IConfirmationPrinter
{
    public byte[] Print(OrderLetter letter, DateTime issuedAt)
    {
        try
        {
            using var document = NewDocument();
            var english = letter.Language == "en";
            string T(string german, string en) => english ? en : german;
            var culture = CultureInfo.InvariantCulture;
            var heading = T("Auftragsbestätigung", "Order confirmation");
            document.Info.Title = heading + " " + letter.Number;
            var small = Face(9);
            var body = Face(10);
            var bold = Face(10, true);
            var accent = new XSolidBrush(XColor.FromArgb(0, 98, 79));
            XGraphics canvas = null!;
            double y = 0;
            void Page()
            {
                if (document.PageCount >= 32) throw ModuleException.Invalid();
                canvas?.Dispose();
                var page = document.AddPage();
                page.Size = PageSize.A4;
                canvas = XGraphics.FromPdfPage(page);
                canvas.DrawRectangle(accent, Left, 38, Width, 4);
                canvas.DrawString(heading + " · " + letter.Number, small, Gray, Left, 790, XStringFormats.TopLeft);
                canvas.DrawString(T("Seite ", "Page ") + document.PageCount, small, Gray, Left + Width, 790,
                    XStringFormats.TopRight);
                y = 58;
            }
            void TextBlock(string text, XFont face, XBrush brush, int height = 15)
            {
                foreach (var line in Wrap(canvas, face, text, Width))
                {
                    if (y + height > 756) Page();
                    if (line.Length > 0) canvas.DrawString(line, face, brush, Left, y, XStringFormats.TopLeft);
                    y += height;
                }
            }
            string Date(DateTime value) => value.ToString(T("dd.MM.yyyy", "dd MMM yyyy"), culture);
            string Price(string value, bool unit = false)
            {
                var amount = decimal.Parse(value, culture).ToString(unit ? "#,##0.00##" : "N2", culture);
                return english ? amount : amount.Replace(',', '_').Replace('.', ',').Replace('_', '.');
            }
            try
            {
                Page();
                TextBlock(letter.Company, Face(14, true), accent, 20);
                var header = letter.Header.Split('\n');
                if (header[0].Trim() == letter.Company) header = header[1..];
                if (header.Length > 0) TextBlock(string.Join('\n', header), small, Gray, 13);
                y += 14;
                TextBlock(letter.Recipient, body, Ink);
                y += 20;
                TextBlock(document.Info.Title, Face(17, true), Ink, 24);
                TextBlock(T("Auftrag vom ", "Ordered on ") + Date(letter.OrderedAt) +
                    T(" · Bestätigung vom ", " · Confirmed on ") + Date(issuedAt), small, Gray);
                y += 12;
                TextBlock(letter.Title, Face(12, true), accent, 18);
                if (letter.QuoteRevision != null)
                {
                    TextBlock(T("Angebot · Stand ", "Quotation · revision ") + letter.QuoteRevision +
                        T(" · Variante ", " · Option ") + letter.Variant, bold, Ink);
                    if (!string.IsNullOrEmpty(letter.Introduction))
                    {
                        TextBlock(T("Wortlaut aus dem Angebot", "Text from the quotation"), small, Gray);
                        TextBlock(letter.Introduction, body, Ink);
                    }
                    var index = 0;
                    foreach (var line in letter.Lines)
                    {
                        if (y + 60 > 756) Page();
                        y += 10;
                        TextBlock(++index + ". " + line.Name + (line.Package == null ? "" : " · " + line.Package), bold, Ink);
                        var quantity = english ? line.Quantity : line.Quantity.Replace('.', ',');
                        TextBlock(quantity + " " + line.Unit + " × " + Price(line.UnitNet, true) + " " + letter.Currency +
                            " = " + Price(line.Net) + " " + letter.Currency, body, Gray);
                    }
                    if (y + 64 > 756) Page();
                    y += 16;
                    TextBlock(T("Summe netto ", "Net total ") + Price(letter.Net!) + " " + letter.Currency,
                        Face(13, true), accent, 20);
                }
                else TextBlock(T("Bestätigung des oben genannten Auftrags ohne Preisangaben.",
                    "Confirmation of the order above without price information."), body, Ink);
                TextBlock(T("Keine Rechnung.", "This is not an invoice."), small, Gray);
            }
            finally
            {
                canvas?.Dispose();
            }
            return WriteDocument(document);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            throw ModuleException.Unavailable();
        }
    }
}
