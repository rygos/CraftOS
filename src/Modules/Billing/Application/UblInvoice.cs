using System.Globalization;
using System.Text;
using System.Xml.Linq;
using CraftOS.Billing.Contracts.V1;

namespace CraftOS.Billing;

public static class UblInvoice
{
    internal static readonly XNamespace Invoice = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    private static readonly XNamespace Credit = "urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2";
    internal static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    internal static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";

    private static XElement Field(string name, string value) => new(Cbc + name, value);
    private static XElement Group(string name, params object?[] children) => new(Cac + name, children);
    private static XElement Date(string name, DateOnly value) =>
        Field(name, value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    private static XElement Amount(string name, string value) =>
        new(Cbc + name, new XAttribute("currencyID", "EUR"), value);
    private static XElement Endpoint(string email) => new(Cbc + "EndpointID", new XAttribute("schemeID", "EM"), email);
    private static XElement Address(BillAddress address) => Group("PostalAddress",
        Field("StreetName", address.Street), Field("CityName", address.City), Field("PostalZone", address.PostalCode),
        Group("Country", Field("IdentificationCode", address.Country)));
    private static XElement Vat() => Group("TaxScheme", Field("ID", "VAT"));

    private static XElement Supplier(InvoiceSeller seller, string? vendor) =>
        Group("AccountingSupplierParty", Group("Party", Endpoint(seller.Email),
            vendor == null ? null : Group("PartyIdentification", Field("ID", vendor)),
            Address(seller.Address), Group("PartyTaxScheme", Field("CompanyID", seller.VatId), Vat()),
            Group("PartyLegalEntity", Field("RegistrationName", seller.Name)),
            Group("Contact", Field("Name", seller.Contact), Field("Telephone", seller.Phone),
                Field("ElectronicMail", seller.Email))));

    private static XElement Customer(InvoiceRoute recipient, string? buyerVatId) =>
        Group("AccountingCustomerParty", Group("Party", Endpoint(recipient.Email),
            Group("PartyIdentification", Field("ID", recipient.Party.Number)), Address(recipient.Party.Address),
            buyerVatId == null ? null : Group("PartyTaxScheme", Field("CompanyID", buyerVatId), Vat()),
            Group("PartyLegalEntity", Field("RegistrationName", recipient.Party.Name))));

    private static XElement TaxSubtotal(TaxGroup group) =>
        Group("TaxSubtotal", Amount("TaxableAmount", group.Net), Amount("TaxAmount", group.Tax),
            Group("TaxCategory", Field("ID", group.Category), Field("Percent", group.Rate),
                group.Category == "AE" ? Field("TaxExemptionReasonCode", "VATEX-EU-AE") : null,
                group.LegalText == null ? null : Field("TaxExemptionReason", group.LegalText), Vat()));

    private static XElement Line(InvoiceLine row, int number, string rate, string category, bool credit)
    {
        XElement Quantity(string name) => new(Cbc + name, new XAttribute("unitCode", row.UnitCode), row.Quantity);
        // The contract gives a price for the whole lot. Keep its exact base quantity, including fractions.
        return Group(credit ? "CreditNoteLine" : "InvoiceLine", Field("ID", number.ToString(CultureInfo.InvariantCulture)),
            Quantity(credit ? "CreditedQuantity" : "InvoicedQuantity"), Amount("LineExtensionAmount", row.Net),
            Group("Item", Field("Name", row.Name), Group("ClassifiedTaxCategory",
                Field("ID", category), Field("Percent", rate), Vat())),
            Group("Price", Amount("PriceAmount", row.Net), Quantity("BaseQuantity")));
    }

    public static byte[] Write(InvoiceRecord document)
    {
        var terms = document.Terms;
        var route = terms.Route;
        var seller = terms.Rule.Seller;
        var totals = terms.Totals;
        var note = "Testbeleg · " + terms.Subject + (terms.Note == null ? "" : " · " + terms.Note);
        TaxGroup[] groups = terms.Tax?.Groups ?? [new("S", totals.Rate, totals.Net, totals.Tax, null)];
        if (groups[0].LegalText != null) note += " · " + groups[0].LegalText;
        var stage = terms.Settlement;
        if (stage != null) note += " · " + string.Join(" · ", ProgressRules.Statement(terms));
        var change = terms.Correction;
        var credit = change?.Kind == "cancellation";
        var code = credit ? "381" : change != null ? "384" : stage?.Kind is "instalment" or "partial" ? "326" : "380";
        if (change != null)
        {
            note += (credit ? " · Vollstorno zu " : " · Korrekturrechnung zu ") + change.Source.Number;
            if (change.Cancellation is { } reversal) note += " nach Storno " + reversal.Number;
        }
        static XElement Reference(DocumentLink link) => Group("BillingReference",
            Group("InvoiceDocumentReference", Field("ID", link.Number), Date("IssueDate", link.IssuedOn)));
        var invoice = new XDocument(new XElement(credit ? Credit + "CreditNote" : Invoice + "Invoice",
            new XAttribute(XNamespace.Xmlns + "ubl", credit ? Credit : Invoice), new XAttribute(XNamespace.Xmlns + "cac", Cac),
            new XAttribute(XNamespace.Xmlns + "cbc", Cbc),
            Field("CustomizationID", "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0"),
            Field("ProfileID", "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0"),
            Field("ID", document.Number), Date("IssueDate", document.IssuedOn), credit ? null : Date("DueDate", document.DueOn),
            Field(credit ? "CreditNoteTypeCode" : "InvoiceTypeCode", code), Field("Note", note), Field("DocumentCurrencyCode", "EUR"),
            Field("BuyerReference", route.BuyerReference),
            stage?.Kind == "advance" ? Group("InvoicePeriod", Date("StartDate", terms.ServiceDate),
                Date("EndDate", terms.ServiceDate)) : null,
            Group("OrderReference", Field("ID", terms.OrderReference ?? "NA"),
                Field("SalesOrderID", terms.Order.Number)),
            stage?.Previous.Select(item => Group("BillingReference",
                Group("InvoiceDocumentReference", Field("ID", item.Number), Date("IssueDate", item.IssuedOn)))),
            change == null ? null : Reference(change.Source),
            change?.Cancellation == null ? null : Reference(change.Cancellation),
            Supplier(seller, route.VendorNumber), Customer(route, terms.Tax?.Selection.Reverse?.VatId),
            stage?.Kind == "advance" ? null : Group("Delivery", Date("ActualDeliveryDate", terms.ServiceDate)),
            Group("PaymentMeans", Field("PaymentMeansCode", "58"), Field("PaymentID", document.Number),
                Group("PayeeFinancialAccount", Field("ID", seller.Iban), Field("Name", seller.Name))),
            credit ? Group("PaymentTerms", Field("Note", "Vollstorno. Keine Zahlung veranlassen.")) :
                PaymentRules.StructuredTerms(document) is { } plan ? Group("PaymentTerms", Field("Note", plan)) : null,
            Group("TaxTotal", Amount("TaxAmount", totals.Tax), groups.Select(TaxSubtotal)),
            Group("LegalMonetaryTotal", Amount("LineExtensionAmount", totals.Net), Amount("TaxExclusiveAmount", totals.Net),
                Amount("TaxInclusiveAmount", totals.Gross),
                stage == null ? null : Amount("PrepaidAmount", stage.CreditGross), Amount("PayableAmount", totals.Payable)),
            ProgressRules.Lines(terms).Select((row, index) => Line(row, index + 1,
                terms.Tax == null ? totals.Rate :
                    (terms.Tax.Selection.Lines[index].BasisPoints / 100m).ToString(CultureInfo.InvariantCulture),
                groups[0].Category, credit))));
        return Encoding.UTF8.GetBytes(invoice.ToString(SaveOptions.DisableFormatting));
    }
}
