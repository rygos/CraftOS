using CraftOS.Billing.Contracts.V1;
using static CraftOS.Billing.InvoiceRules;

namespace CraftOS.Billing;

public static partial class ElectronicRules
{
    private static ReceivedInvoice ParseUbl(Fields root)
    {
        root.Expect("CustomizationID", "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0", "profile");
        root.Expect("ProfileID", "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0", "profile");
        var number = root.Field("ID", 80);
        var issued = Date(root.Field("IssueDate"));
        var due = Date(root.Field("DueDate"));
        var type = root.Field("InvoiceTypeCode");
        var note = root.Optional("Note", 32768);
        root.Expect("DocumentCurrencyCode", "EUR", "profile");
        var buyerReference = root.Field("BuyerReference", 100);
        var period = root.Maybe("InvoicePeriod");
        var order = root.Maybe("OrderReference");
        var purchase = order?.Field("ID", 100);
        var sale = order?.Optional("SalesOrderID", 100);
        var previous = root.Many("BillingReference", 200).Select(group =>
        {
            var reference = group.Group("InvoiceDocumentReference");
            return new PriorReference(reference.Field("ID", 80), Date(reference.Field("IssueDate")));
        }).ToArray();

        var supplier = root.Group("AccountingSupplierParty").Group("Party");
        var seller = UblParty(supplier, true);
        var contact = supplier.Group("Contact");
        var name = contact.Field("Name", 100);
        var phone = contact.Field("Telephone", 48);
        Require(Email(contact.Field("ElectronicMail", 254)) == seller.Email);
        var buyer = UblParty(root.Group("AccountingCustomerParty").Group("Party"), false);
        var service = period == null ? Date(root.Group("Delivery").Field("ActualDeliveryDate")) : Date(period.Field("StartDate"));
        if (period != null) Require(Date(period.Field("EndDate")) == service);
        var means = root.Group("PaymentMeans");
        means.Expect("PaymentMeansCode", "58", "profile");
        var payment = means.Field("PaymentID", 100);
        var account = means.Group("PayeeFinancialAccount");
        var iban = Iban(account.Field("ID", 32));
        account.Expect("Name", seller.Name);
        var conditions = root.Maybe("PaymentTerms")?.Field("Note", 2048, paymentTerms: true);
        var totals = root.Group("TaxTotal");
        var tax = totals.Amount("TaxAmount", true);
        var groups = totals.Many("TaxSubtotal", 10).Select(UblTax).ToArray();
        var monetary = root.Group("LegalMonetaryTotal");
        var net = monetary.Amount("LineExtensionAmount", true);
        Require(monetary.Amount("TaxExclusiveAmount", true) == net, "amount");
        var gross = monetary.Amount("TaxInclusiveAmount", true);
        var prepaid = monetary.Has("PrepaidAmount") ? monetary.Amount("PrepaidAmount", true) : "0.00";
        var payable = monetary.Amount("PayableAmount", true);
        var lines = root.Many("InvoiceLine", 200).Select(UblPosition).ToArray();
        return new(number, type, issued, due, service, period != null, note, seller, name, phone, buyer,
            buyerReference, purchase == "NA" ? null : purchase, sale, iban, payment, previous, lines, groups,
            net, tax, gross, prepaid, payable, conditions);
    }

    private static ReceivedParty UblParty(Fields party, bool seller)
    {
        var email = Email(party.Field("EndpointID", 254, "schemeID", "EM"));
        var code = party.Maybe("PartyIdentification")?.Field("ID", 100);
        var address = party.Group("PostalAddress");
        var street = address.Field("StreetName");
        var city = address.Field("CityName");
        var place = Address(street, address.Field("PostalZone"), city, address.Group("Country").Field("IdentificationCode"));
        var tax = party.Maybe("PartyTaxScheme");
        var vat = tax == null ? null : VatId(tax.Field("CompanyID"));
        tax?.Group("TaxScheme").Expect("ID", "VAT");
        Require(!seller || vat != null);
        return new(party.Group("PartyLegalEntity").Field("RegistrationName"), place, email, vat, code);
    }

    private static TaxGroup UblTax(Fields group)
    {
        var net = group.Amount("TaxableAmount", true);
        var tax = group.Amount("TaxAmount", true);
        var category = group.Group("TaxCategory");
        var id = category.Field("ID");
        var rate = category.Amount("Percent", scale: 4);
        if (id == "AE") category.Expect("TaxExemptionReasonCode", "VATEX-EU-AE", "tax");
        var reason = category.Optional("TaxExemptionReason", 500);
        category.Group("TaxScheme").Expect("ID", "VAT");
        return new(id, rate, net, tax, reason);
    }

    private static ReceivedLine UblPosition(Fields line)
    {
        var id = line.Field("ID", 80);
        var quantity = line.Quantity("InvoicedQuantity");
        var net = line.Amount("LineExtensionAmount", true);
        var item = line.Group("Item");
        var name = item.Field("Name", 500);
        var tax = item.Group("ClassifiedTaxCategory");
        var category = tax.Field("ID");
        var rate = tax.Amount("Percent", scale: 4);
        tax.Group("TaxScheme").Expect("ID", "VAT");
        var price = line.Group("Price");
        var amount = price.Amount("PriceAmount", true, 6);
        var basis = price.Has("BaseQuantity") ? price.Quantity("BaseQuantity") : ("1", quantity.Unit);
        return Position(id, name, quantity, basis, amount, net, category, rate);
    }
}
