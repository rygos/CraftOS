using System.Globalization;
using CraftOS.Billing;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using PdfSharp;
using PdfSharp.Drawing;

namespace CraftOS.Host;

internal sealed partial class LetterPrinter : IInvoicePrinter
{
    public byte[] Print(InvoiceRecord invoice, bool hybrid = false)
    {
        try
        {
            using var document = NewDocument();
            var terms = invoice.Terms;
            if (hybrid && terms.Route.Kind != "b2b") throw ModuleException.Invalid();
            var customer = terms.Route.Party;
            var seller = terms.Rule.Seller;
            var totals = terms.Totals;
            var stage = terms.Settlement;
            var change = terms.Correction;
            var credit = change?.Kind == "cancellation";
            var documentKind = credit ? "Stornorechnung" : change != null ? "Korrekturrechnung" :
                stage == null ? "Rechnung" : ProgressRules.Label(stage.Kind);
            var title = documentKind + " " + invoice.Number;
            document.Info.Title = title;
            var accent = new XSolidBrush(XColor.FromArgb(0, 98, 79));
            var tint = new XSolidBrush(XColor.FromArgb(237, 247, 241));
            var body = Face(10);
            var bold = Face(10, true);
            var small = Face(9);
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
                canvas.DrawString(title + " · Testbeleg", small, Gray, Left, 786, XStringFormats.TopLeft);
                canvas.DrawString("Seite " + document.PageCount, small, Gray, Left + Width, 786, XStringFormats.TopRight);
                y = 56;
            }
            void Space(double height)
            {
                if (height + y > 755) Page();
            }
            void Block(string text, XFont face, XBrush color, int height = 15)
            {
                foreach (var line in Wrap(canvas, face, text, Width))
                {
                    Space(height);
                    if (line.Length > 0) canvas.DrawString(line, face, color, Left, y, XStringFormats.TopLeft);
                    y += height;
                }
            }
            void Row(string label, string value, bool strong = false)
            {
                var face = strong ? bold : body;
                var brush = strong ? accent : Ink;
                if (strong) canvas.DrawRectangle(tint, Left, y - 4, Width, 22);
                canvas.DrawString(label, face, brush, Left + 8, y, XStringFormats.TopLeft);
                canvas.DrawString(value, face, brush, Left + Width - 8, y, XStringFormats.TopRight);
                y += 24;
            }
            static string AddressOf(BillAddress a) => a.Street + " · " + a.PostalCode + " " + a.City + " · " + a.Country;
            static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
            string Amount(string value)
            {
                var number = decimal.Parse(value, CultureInfo.InvariantCulture);
                return (credit ? -number : number).ToString("N2", CultureInfo.GetCultureInfo("de-DE")) + " EUR";
            }
            try
            {
                Page();
                Block(seller.Name, Face(14, true), accent, 20);
                Block(AddressOf(seller.Address), small, Gray);
                Block("USt-IdNr. " + seller.VatId + " · " + seller.Contact + " · " + seller.Phone + " · " + seller.Email,
                    small, Gray);
                y += 22;
                Block(customer.Name, bold, Ink);
                Block(customer.Address.Street, body, Ink);
                Block(customer.Address.PostalCode + " " + customer.Address.City + " · " + customer.Address.Country, body, Ink);
                if (hybrid)
                {
                    if (terms.Tax?.Selection.Reverse is { } proof) Block("USt-IdNr. " + proof.VatId, small, Gray);
                    Block("Käuferreferenz " + terms.Route.BuyerReference +
                        (terms.OrderReference == null ? "" : " · Bestellung " + terms.OrderReference), small, Gray);
                }
                y += 20;
                Block(title, Face(17, true), Ink, 26);
                Block("Ausgestellt am " + Date(invoice.IssuedOn) + (stage?.Kind == "advance" ? " · Geplant für " : " · Leistung am ") +
                    Date(terms.ServiceDate) +
                    " · Auftrag " + terms.Order.Number, small, Gray);
                if (change != null)
                {
                    Block((credit ? "Vollstorno zu " : "Berichtigung zu ") + change.Source.Number +
                        " vom " + Date(change.Source.IssuedOn), bold, Ink);
                    if (change.Cancellation is { } reversal)
                        Block("Nach Storno " + reversal.Number + " vom " + Date(reversal.IssuedOn), small, Gray);
                }
                y += 12;
                Block(terms.Subject, Face(12, true), accent, 19);
                if (terms.Note != null) Block(terms.Note, body, Ink);
                y += 9;
                void Header() => Row("Leistung und Menge", "Betrag netto", true);
                Space(90);
                Header();
                var index = 0;
                foreach (var line in ProgressRules.Lines(terms))
                {
                    var lines = Wrap(canvas, body, ++index + ". " + line.Name, Width - 16).ToArray();
                    if (y + lines.Length * 15 + 24 > 755) { Page(); Header(); }
                    foreach (var label in lines)
                    {
                        canvas.DrawString(label, body, Ink, Left + 8, y, XStringFormats.TopLeft);
                        y += 15;
                    }
                    var marking = "";
                    if (terms.Tax?.Selection.Lines[index - 1] is { } taxLine)
                    {
                        if (taxLine.BasisPoints != 0) marking += " · " + taxLine.BasisPoints / 100 + " % USt.";
                        if (taxLine.Cost == "labor") marking += " · Arbeitskosten";
                    }
                    Row(line.Quantity.Replace('.', ',') + " " + line.Unit + marking, Amount(line.Net));
                }
                if (stage != null)
                {
                    y += 6;
                    foreach (var line in ProgressRules.Statement(terms)) Block(line, small, Gray);
                    y += 9;
                }
                if (terms.Tax?.Groups[0].LegalText is { } legal)
                {
                    Block(legal, bold, Ink);
                    y += 7;
                }
                Space((stage == null ? 140 : 192) + (terms.Tax?.Groups.Length > 1 ? 36 : 0));
                canvas.DrawRectangle(tint, Left, y - 5, Width, 1);
                Row("Nettosumme", Amount(totals.Net));
                if (terms.Tax == null) Row("Umsatzsteuer " + totals.Rate + " %", Amount(totals.Tax));
                else foreach (var group in terms.Tax.Groups.Where(g => g.Category == "S"))
                    Row("Umsatzsteuer " + group.Rate + " % auf " + Amount(group.Net), Amount(group.Tax));
                Row(terms.Tax?.Groups[0].LegalText == null ? "Rechnungsbetrag brutto" : "Rechnungsbetrag",
                    Amount(totals.Gross), stage == null);
                if (stage != null)
                {
                    Row("Bereits angerechnet", Amount(stage.CreditGross));
                    Row("Jetzt zu zahlen", Amount(totals.Payable), true);
                }
                y += 7;
                if (credit) Block("Die ursprüngliche Forderung ist aufgehoben. Bitte nicht überweisen.", bold, Ink);
                else
                {
                    Block(totals.Payable == "0.00" ? "Der Betrag ist vollständig abgedeckt." :
                        "Zahlbar bis " + Date(invoice.DueOn) + " · Verwendungszweck " + invoice.Number, bold, Ink);
                    if (terms.Plan != null)
                    {
                        var claim = PaymentRules.Claim(invoice, terms.Plan, [], invoice.IssuedOn);
                        if (claim.Discount is { } discount)
                        {
                            var percent = (discount.BasisPoints / 100m).ToString("F2", CultureInfo.GetCultureInfo("de-DE"));
                            Block(percent + " % Skonto bis " + Date(discount.Until) + " · Abzug " + Amount(discount.Amount) +
                                " · Zahlbetrag " + Amount(discount.Discounted), bold, accent);
                        }
                        else foreach (var rate in claim.Rates)
                            Block("Rate " + rate.Number + " bis " + Date(rate.DueOn) + " · " + Amount(rate.Amount), body, Ink);
                    }
                    Block("IBAN " + seller.Iban + " · " + seller.Name, body, Ink);
                }
                if (terms.Tax?.Labor is { } work)
                {
                    Space(72);
                    y += 10;
                    Block("Arbeitskosten nach § 35a EStG · Positionen " + string.Join(", ", work.Positions), bold, Ink);
                    var split = terms.Tax.Groups[0].Category == "S"
                        ? Amount(work.Net) + " netto + " + Amount(work.Tax) + " Umsatzsteuer = " : "";
                    Block(split + Amount(work.Gross) + " im Rechnungsbetrag enthalten.", body, Ink);
                    Block("Die persönliche steuerliche Begünstigung ist gesondert zu prüfen.", small, Gray);
                }
                if (terms.PropertyService)
                {
                    y += 5;
                    Block("Bitte bewahren Sie diese Rechnung für die Grundstücksleistung zwei Jahre auf. " +
                        "Die Frist beginnt mit Ablauf des Kalenderjahrs der Ausstellung.", small, Gray);
                }
                y += 10;
                if (hybrid) Block("ZUGFeRD · EN 16931 · Rechnungsdaten in factur-x.xml", small, Gray);
                Block("Testbeleg · Bitte keine Zahlung veranlassen.", small, accent);
            }
            finally { canvas?.Dispose(); }
            return WriteDocument(document);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            throw ModuleException.Unavailable();
        }
    }
}
