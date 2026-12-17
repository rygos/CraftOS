using System.Globalization;
using System.Text;
using System.Xml.Linq;
using CraftOS.Billing.Contracts.V1;

namespace CraftOS.Billing;

public static class UblInvoice
{
    private static readonly XNamespace Invoice = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    private static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    private static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";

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

    private static XElement Customer(InvoiceRoute recipient) =>
        Group("AccountingCustomerParty", Group("Party", Endpoint(recipient.Email),
            Group("PartyIdentification", Field("ID", recipient.Party.Number)), Address(recipient.Party.Address),
            Group("PartyLegalEntity", Field("RegistrationName", recipient.Party.Name))));

    private static XElement Category(string name, string rate) =>
        Group(name, Field("ID", "S"), Field("Percent", rate), Vat());

    private static XElement Line(InvoiceLine row, int number, string rate)
    {
        XElement Quantity(string name) => new(Cbc + name, new XAttribute("unitCode", row.UnitCode), row.Quantity);
        // The contract gives a price for the whole lot. Keep its exact base quantity, including fractions.
        return Group("InvoiceLine", Field("ID", number.ToString(CultureInfo.InvariantCulture)),
            Quantity("InvoicedQuantity"), Amount("LineExtensionAmount", row.Net),
            Group("Item", Field("Name", row.Name), Category("ClassifiedTaxCategory", rate)),
            Group("Price", Amount("PriceAmount", row.Net), Quantity("BaseQuantity")));
    }

    public static byte[] Write(InvoiceRecord document)
    {
        var terms = document.Terms;
        var route = terms.Route;
        var seller = terms.Rule.Seller;
        var totals = terms.Totals;
        var note = "Testbeleg · " + terms.Subject + (terms.Note == null ? "" : " · " + terms.Note);
        var stage = terms.Settlement;
        if (stage != null) note += " · " + string.Join(" · ", ProgressRules.Statement(terms));
        var code = stage?.Kind is "instalment" or "partial" ? "326" : "380";
        var invoice = new XDocument(new XElement(Invoice + "Invoice",
            new XAttribute(XNamespace.Xmlns + "ubl", Invoice), new XAttribute(XNamespace.Xmlns + "cac", Cac),
            new XAttribute(XNamespace.Xmlns + "cbc", Cbc),
            Field("CustomizationID", "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0"),
            Field("ProfileID", "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0"),
            Field("ID", document.Number), Date("IssueDate", document.IssuedOn), Date("DueDate", document.DueOn),
            Field("InvoiceTypeCode", code), Field("Note", note), Field("DocumentCurrencyCode", "EUR"),
            Field("BuyerReference", route.BuyerReference),
            stage?.Kind == "advance" ? Group("InvoicePeriod", Date("StartDate", terms.ServiceDate),
                Date("EndDate", terms.ServiceDate)) : null,
            Group("OrderReference", Field("ID", terms.OrderReference ?? "NA"),
                Field("SalesOrderID", terms.Order.Number)),
            stage?.Previous.Select(item => Group("BillingReference",
                Group("InvoiceDocumentReference", Field("ID", item.Number), Date("IssueDate", item.IssuedOn)))),
            Supplier(seller, route.VendorNumber), Customer(route),
            stage?.Kind == "advance" ? null : Group("Delivery", Date("ActualDeliveryDate", terms.ServiceDate)),
            Group("PaymentMeans", Field("PaymentMeansCode", "58"), Field("PaymentID", document.Number),
                Group("PayeeFinancialAccount", Field("ID", seller.Iban), Field("Name", seller.Name))),
            Group("TaxTotal", Amount("TaxAmount", totals.Tax), Group("TaxSubtotal",
                Amount("TaxableAmount", totals.Net), Amount("TaxAmount", totals.Tax), Category("TaxCategory", totals.Rate))),
            Group("LegalMonetaryTotal", Amount("LineExtensionAmount", totals.Net), Amount("TaxExclusiveAmount", totals.Net),
                Amount("TaxInclusiveAmount", totals.Gross),
                stage == null ? null : Amount("PrepaidAmount", stage.CreditGross), Amount("PayableAmount", totals.Payable)),
            ProgressRules.Lines(terms).Select((row, index) => Line(row, index + 1, totals.Rate))));
        return Encoding.UTF8.GetBytes(invoice.ToString(SaveOptions.DisableFormatting));
    }
}
