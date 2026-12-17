using System.Globalization;
using CraftOS.Context;
using CraftOS.Sales.Contracts.V1;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace CraftOS.Host;

internal sealed partial class LetterPrinter : IQuotePrinter
{
    private sealed record QuotePaper(Guid Id, long Revision, string Language, string Currency, DateOnly Issued,
        DateOnly ValidUntil, string Company, string Header, string Brand, string Color, string? Logo, string Recipient,
        string Title, string Introduction, string Variant, QuotePrintLine[] Items, PackagePrice[] Packages, string Net);

    private sealed class QuotePages(PdfDocument document, QuotePaper draft, XImage? logo, SignedAcceptance? receipt) : IDisposable
    {
        private readonly bool en = draft.Language == "en";
        private readonly XBrush brand = new XSolidBrush(Accent(draft.Color));
        private readonly XPen divider = new(XColor.FromArgb(207, 220, 216), .7);
        private readonly XFont normal = Face(10);
        private readonly XFont small = Face(9);
        private readonly XFont label = Face(9, true);
        private const double Right = Left + Width;
        private XGraphics canvas = null!;
        private double y;
        private string T(string german, string english) => en ? english : german;

        private string Date(DateOnly date) =>
            date.ToString(T("dd.MM.yyyy", "dd MMM yyyy"), CultureInfo.InvariantCulture);

        private string Amount(string net, bool unitPrice = false)
        {
            var value = decimal.Parse(net, CultureInfo.InvariantCulture);
            var english = value.ToString(unitPrice ? "#,##0.00##" : "N2", CultureInfo.InvariantCulture);
            return en ? english : english.Replace(',', '_').Replace('.', ',').Replace('_', '.');
        }

        private void LeftText(string text, XFont font, XBrush brush, double left, double top) =>
            canvas.DrawString(text, font, brush, left, top, XStringFormats.TopLeft);

        private void RightText(string text, XFont font, XBrush brush, double right, double top) =>
            canvas.DrawString(text, font, brush, right, top, XStringFormats.TopRight);

        private void Next()
        {
            if (document.PageCount >= 32) throw ModuleException.Invalid();
            canvas?.Dispose();
            var page = document.AddPage();
            page.Size = PageSize.A4;
            canvas = XGraphics.FromPdfPage(page);
            var layout = draft;
            canvas.DrawRectangle(brand, Left, 38, Width, 4);
            var status = receipt == null ? T("Angebotsentwurf", "Draft quotation") :
                T("Angenommenes Angebot", "Accepted quotation");
            canvas.DrawLine(divider, Left, 782, Right, 782);
            LeftText(status + " · " + draft.Id.ToString("D") + " · " + T("Stand ", "Revision ") + draft.Revision,
                small, Gray, Left, 793);
            RightText(T("Seite ", "Page ") + document.PageCount, small, Gray, Right, 793);
            if (document.PageCount > 1)
            {
                y = Block(canvas, layout.Brand, Face(12, true), brand, Left, 56, 315, 16, 3) + 22;
                RightText(status, label, Gray, Right, 59);
                return;
            }
            if (logo != null) canvas.DrawImage(logo, Left, 53, 105, 42);
            var wordmark = Block(canvas, layout.Brand, Face(15, true), brand, Left, logo == null ? 56 : 101, 218, 19, 5);
            var company = Block(canvas, layout.Company, Face(10, true), Ink, 295, 56, 244, 14, 6);
            var header = layout.Header.Split('\n');
            if (header.Length > 1 && header[0] == layout.Company) header = header[1..];
            var end = Block(canvas, string.Join('\n', header), small, Gray, 295, company + 3, 244, 12, 12);
            y = Math.Max(end, wordmark) + 22;
            RightText(status, label, brand, Right, y);
            RightText(Date(draft.Issued), small, Gray, Right, y + 16);
            RightText(T("Gültig bis ", "Valid until ") + Date(draft.ValidUntil), small, Gray, Right, y + 30);
            y = Math.Max(y + 44, Block(canvas, layout.Recipient, normal, Ink, Left, y, 300, 14, 12)) + 18;
        }

        private void Paragraph(string text, XFont font, XBrush brush, double step = 14)
        {
            var lines = Wrap(canvas, font, text, Width).ToArray();
            foreach (var line in lines)
            {
                if (y + step > 758) Next();
                if (line.Length > 0) LeftText(line, font, brush, Left, y);
                y += step;
            }
            y += 10;
        }

        private void Columns()
        {
            LeftText(T("Leistung", "Item"), label, Gray, Left, y);
            RightText(T("Menge", "Quantity"), label, Gray, 323, y);
            RightText(T("Einzelpreis", "Unit price"), label, Gray, 430, y);
            RightText(T("Netto", "Net") + " · " + draft.Currency, label, Gray, Right, y);
            y += 18;
            canvas.DrawLine(divider, Left, y, Right, y);
        }

        private void Item(int index, QuotePrintLine line)
        {
            var type = line.Kind switch
            {
                "fixed" => T("Pflichtposition", "Fixed item"),
                "alternative" => T("Alternative ", "Alternative ") + line.Group,
                "optional" => T("Optional", "Optional"),
                "demand" => T("Auf Bedarf", "On demand"),
                _ => throw ModuleException.Invalid()
            };
            var note = type + (line.Selected ? T(" · enthalten", " · included") : T(" · nicht enthalten", " · excluded"));
            if (line.Package != null) note += " · " + line.Package;
            var names = Wrap(canvas, normal, index + ". " + line.Name, 192).ToArray();
            var notes = Wrap(canvas, small, note, 192).ToArray();
            var single = line.Quantity == "1";
            var unit = en ? line.Unit.ToUpperInvariant() switch
            {
                "STK" => single ? "pc" : "pcs", "SATZ" or "SET" => single ? "set" : "sets",
                "PAKET" => single ? "package" : "packages", "PAU" => single ? "lot" : "lots",
                "M" => "m", "H" => "h", "KM" => "km", _ => line.Unit
            } : line.Unit;
            var quantity = (en ? line.Quantity : line.Quantity.Replace('.', ',')) + " " + unit;
            var qty = Wrap(canvas, normal, quantity, 64).ToArray();
            var height = 20 + Math.Max(names.Length + notes.Length, qty.Length) * 13;
            if (y + height > 754)
            {
                Next();
                Columns();
            }
            for (var i = 0; i < names.Length; i++) LeftText(names[i], normal, Ink, Left, y + 8 + i * 13);
            for (var i = 0; i < notes.Length; i++) LeftText(notes[i], small, Gray, Left, y + 9 + (names.Length + i) * 13);
            for (var i = 0; i < qty.Length; i++) RightText(qty[i], normal, Ink, 323, y + 8 + i * 13);
            RightText(Amount(line.UnitNet, true), small, Ink, 430, y + 8);
            RightText(Amount(line.Net), label, line.Selected ? Ink : Gray, Right, y + 8);
            y += height;
            canvas.DrawLine(divider, Left, y, Right, y);
        }

        public void Render()
        {
            Next();
            Paragraph(draft.Title, Face(16, true), Ink, 21);
            Paragraph(draft.Introduction, normal, Ink);
            y += 8;
            if (y + 130 > 750) Next();
            Paragraph(T("Variante · ", "Variant · ") + draft.Variant, Face(12, true), brand, 17);
            Columns();
            for (var i = 0; i < draft.Items.Length; i++) Item(i + 1, draft.Items[i]);
            y += 16;
            foreach (var pack in draft.Packages)
            {
                var names = Wrap(canvas, small, T("Davon Paket · ", "Of which package · ") + pack.Name, 320).ToArray();
                if (y + 13 * names.Length > 746) Next();
                RightText(Amount(pack.Net) + " " + draft.Currency, label, Gray, Right, y);
                foreach (var name in names)
                {
                    LeftText(name, small, Gray, Left, y);
                    y += 13;
                }
                y += 6;
            }
            if (y + 72 > 758) Next();
            LeftText(T("Auswahl netto", "Selected net total"), Face(12, true), brand, Left, y + 6);
            RightText(Amount(draft.Net) + " " + draft.Currency, Face(12, true), brand, Right, y + 6);
            y += 37;
            if (receipt == null)
            {
                Paragraph(T("Entwurf ohne Freigabe. Alle Beträge verstehen sich ohne Umsatzsteuer.",
                    "Draft pending approval. All amounts exclude VAT."), small, Gray);
                return;
            }
            Paragraph(T("Alle Beträge verstehen sich ohne Umsatzsteuer.", "All amounts exclude VAT."), small, Gray);
            if (y + 400 > 758) Next();
            Paragraph(T("Annahmenachweis", "Acceptance record"), Face(14, true), brand, 19);
            Paragraph(receipt.Declaration, normal, Ink);
            Paragraph(T("Unterzeichnet von ", "Signed by ") + receipt.SignedName + " · " +
                receipt.AcceptedAt.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture), label, Ink);
            if (receipt.Ink is { } strokes)
            {
                if (y + 110 > 758) Next();
                var pen = new XPen(XColors.Black, 1.15);
                foreach (var stroke in strokes)
                    for (var i = 1; i < stroke.Length; i++)
                        canvas.DrawLine(pen, Left + stroke[i - 1].X * .45, y + stroke[i - 1].Y * .45,
                            Left + stroke[i].X * .45, y + stroke[i].Y * .45);
                y += 100;
            }
            Paragraph(T("Einfache elektronische Unterschrift im Kundenportal.",
                "Simple electronic signature in the customer portal."), small, Gray);
            Paragraph(T("Nachweis ", "Record ") + receipt.Id +
                T("\nFreigabe ", "\nRelease ") + receipt.ReleaseId +
                T("\nUnterzeichnendes Konto ", "\nSigning account ") + receipt.UserId +
                T("\nAngebotsdaten (SHA-256) ", "\nQuotation data (SHA-256) ") + receipt.Digest, small, Gray, 13);
        }

        public void Dispose() => canvas?.Dispose();
    }

    public byte[] Create(QuotePrint document)
    {
        var layout = document.Layout;
        return RenderQuote(new(document.Id, document.Revision, document.Language, document.Currency,
            document.Issued, document.ValidUntil, layout.Company, layout.Header, layout.Brand, layout.Color,
            layout.Logo, layout.Recipient, layout.Title, layout.Introduction, document.Variant,
            document.Items, document.Packages, document.Net), null);
    }

    public byte[] Create(AcceptanceProof proof)
    {
        var offer = proof.Offer;
        var variant = offer.Variants.Single(v => v.Id == proof.Acceptance.VariantId);
        return RenderQuote(new(offer.Id, offer.Revision, offer.Language, offer.Currency, offer.Issued, offer.ValidUntil,
            offer.Company, offer.Header, offer.Brand, offer.Color, offer.Logo, offer.Recipient, offer.Title,
            offer.Introduction, variant.Name, variant.Items, variant.Packages, variant.Net), proof.Acceptance);
    }

    private static byte[] RenderQuote(QuotePaper document, SignedAcceptance? receipt)
    {
        try
        {
            using var pdf = NewDocument();
            pdf.Info.Title = document.Title;
            using var logo = Logo(document.Logo);
            using (var pages = new QuotePages(pdf, document, logo, receipt)) pages.Render();
            return WriteDocument(pdf);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            throw ModuleException.Unavailable();
        }
    }
}
