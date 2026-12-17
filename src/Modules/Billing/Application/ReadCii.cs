using CraftOS.Billing.Contracts.V1;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Billing.CiiInvoice;

namespace CraftOS.Billing;

public static partial class ElectronicRules
{
    private static DateOnly CiiDate(Fields date, bool qualified = false) =>
        Date(date.Field("DateTimeString", 8, "format", "102", qualified ? Qdt : Udt), "yyyyMMdd");

    private static ReceivedInvoice ParseCii(Fields root)
    {
        root.Group("ExchangedDocumentContext", Rsm).Group("GuidelineSpecifiedDocumentContextParameter")
            .Expect("ID", Guideline, "profile");
        var doc = root.Group("ExchangedDocument", Rsm);
        var number = doc.Field("ID", 80);
        var type = doc.Field("TypeCode");
        var issued = CiiDate(doc.Group("IssueDateTime"));
        var note = doc.Maybe("IncludedNote")?.Field("Content", 32768);
        var transaction = root.Group("SupplyChainTradeTransaction", Rsm);
        var lines = transaction.Many("IncludedSupplyChainTradeLineItem", 200).Select(CiiPosition).ToArray();
        var agreement = transaction.Group("ApplicableHeaderTradeAgreement");
        var buyerReference = agreement.Field("BuyerReference", 100);
        var seller = CiiParty(agreement.Group("SellerTradeParty"), true, out var contact, out var phone);
        var buyer = CiiParty(agreement.Group("BuyerTradeParty"), false, out _, out _);
        var sale = agreement.Maybe("SellerOrderReferencedDocument")?.Field("IssuerAssignedID", 100);
        var purchase = agreement.Maybe("BuyerOrderReferencedDocument")?.Field("IssuerAssignedID", 100);
        var delivery = transaction.Group("ApplicableHeaderTradeDelivery").Maybe("ActualDeliverySupplyChainEvent");
        var settlement = transaction.Group("ApplicableHeaderTradeSettlement");
        var payment = settlement.Field("PaymentReference", 100);
        settlement.Expect("InvoiceCurrencyCode", "EUR", "profile");
        var means = settlement.Group("SpecifiedTradeSettlementPaymentMeans");
        means.Expect("TypeCode", "58", "profile");
        var account = means.Group("PayeePartyCreditorFinancialAccount");
        var iban = Iban(account.Field("IBANID", 32));
        account.Expect("AccountName", seller.Name);
        var groups = settlement.Many("ApplicableTradeTax", 10).Select(CiiTax).ToArray();
        DateOnly service;
        if (delivery != null) service = CiiDate(delivery.Group("OccurrenceDateTime"));
        else
        {
            var period = settlement.Group("BillingSpecifiedPeriod");
            service = CiiDate(period.Group("StartDateTime"));
            Require(service == CiiDate(period.Group("EndDateTime")));
        }
        var paymentTerms = settlement.Group("SpecifiedTradePaymentTerms");
        var conditions = paymentTerms.Has("Description") ? paymentTerms.Field("Description", 2048, paymentTerms: true) : null;
        var due = CiiDate(paymentTerms.Group("DueDateDateTime"));
        var totals = settlement.Group("SpecifiedTradeSettlementHeaderMonetarySummation");
        var net = totals.Amount("LineTotalAmount");
        Require(totals.Amount("TaxBasisTotalAmount") == net, "amount");
        var tax = totals.Amount("TaxTotalAmount", true);
        var gross = totals.Amount("GrandTotalAmount");
        var prepaid = totals.Has("TotalPrepaidAmount") ? totals.Amount("TotalPrepaidAmount") : "0.00";
        var payable = totals.Amount("DuePayableAmount");
        var previous = settlement.Many("InvoiceReferencedDocument", 200).Select(reference =>
            new PriorReference(reference.Field("IssuerAssignedID", 80),
                CiiDate(reference.Group("FormattedIssueDateTime"), true))).ToArray();
        return new(number, type, issued, due, service, delivery == null, note, seller, contact, phone, buyer,
            buyerReference, purchase == "NA" ? null : purchase, sale, iban, payment, previous, lines, groups,
            net, tax, gross, prepaid, payable, conditions);
    }

    private static ReceivedParty CiiParty(Fields party, bool seller, out string contact, out string phone)
    {
        var code = party.Optional("ID", 100);
        var name = party.Field("Name");
        contact = phone = "";
        string? mail = null;
        if (seller)
        {
            var person = party.Group("DefinedTradeContact");
            contact = person.Field("PersonName", 100);
            phone = person.Group("TelephoneUniversalCommunication").Field("CompleteNumber", 48);
            mail = Email(person.Group("EmailURIUniversalCommunication").Field("URIID", 254));
        }
        var address = party.Group("PostalTradeAddress");
        var postal = address.Field("PostcodeCode");
        var place = Address(address.Field("LineOne"), postal, address.Field("CityName"), address.Field("CountryID"));
        var email = Email(party.Group("URIUniversalCommunication").Field("URIID", 254, "schemeID", "EM"));
        var tax = party.Maybe("SpecifiedTaxRegistration");
        var vat = tax == null ? null : VatId(tax.Field("ID", 11, "schemeID", "VA"));
        Require(!seller || vat != null && mail == email);
        return new(name, place, email, vat, code);
    }

    private static TaxGroup CiiTax(Fields group)
    {
        var tax = group.Amount("CalculatedAmount");
        group.Expect("TypeCode", "VAT");
        var reason = group.Optional("ExemptionReason", 500);
        var net = group.Amount("BasisAmount");
        var id = group.Field("CategoryCode");
        if (id == "AE") group.Expect("ExemptionReasonCode", "VATEX-EU-AE", "tax");
        return new(id, group.Amount("RateApplicablePercent", scale: 4), net, tax, reason);
    }

    private static ReceivedLine CiiPosition(Fields line)
    {
        var id = line.Group("AssociatedDocumentLineDocument").Field("LineID", 80);
        var name = line.Group("SpecifiedTradeProduct").Field("Name", 500);
        var price = line.Group("SpecifiedLineTradeAgreement").Group("NetPriceProductTradePrice");
        var amount = price.Amount("ChargeAmount", scale: 6);
        var quantity = line.Group("SpecifiedLineTradeDelivery").Quantity("BilledQuantity");
        var basis = price.Has("BasisQuantity") ? price.Quantity("BasisQuantity") : ("1", quantity.Unit);
        var settlement = line.Group("SpecifiedLineTradeSettlement");
        var tax = settlement.Group("ApplicableTradeTax");
        tax.Expect("TypeCode", "VAT");
        var category = tax.Field("CategoryCode");
        var rate = tax.Amount("RateApplicablePercent", scale: 4);
        var net = settlement.Group("SpecifiedTradeSettlementLineMonetarySummation").Amount("LineTotalAmount");
        return Position(id, name, quantity, basis, amount, net, category, rate);
    }
}
