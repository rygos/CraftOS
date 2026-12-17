using System.Globalization;
using System.Text;
using System.Xml.Linq;
using CraftOS.Billing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing;

// UN/CEFACT CII, EN 16931 profile of Factur-X 1.09.2. The UBL original remains the numbered record.
public static class CiiInvoice
{
    internal static readonly XNamespace Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
    internal static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
    internal static readonly XNamespace Udt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";
    internal static readonly XNamespace Qdt = "urn:un:unece:uncefact:data:standard:QualifiedDataType:100";
    internal const string Guideline = "urn:cen.eu:en16931:2017";

    private static XElement Field(string name, params object?[] values) => new(Ram + name, values);
    private static XElement Date(string name, DateOnly day, bool qualified = false) =>
        Field(name, new XElement((qualified ? Qdt : Udt) + "DateTimeString", new XAttribute("format", "102"),
            day.ToString("yyyyMMdd", CultureInfo.InvariantCulture)));
    private static XElement Address(BillAddress address) => Field("PostalTradeAddress",
        Field("PostcodeCode", address.PostalCode), Field("LineOne", address.Street),
        Field("CityName", address.City), Field("CountryID", address.Country));
    private static XElement Email(string address) => Field("URIUniversalCommunication",
        Field("URIID", new XAttribute("schemeID", "EM"), address));
    private static XElement Registration(string number) => Field("SpecifiedTaxRegistration",
        Field("ID", new XAttribute("schemeID", "VA"), number));
    private static XElement Seller(InvoiceSeller seller, string? vendor) => Field("SellerTradeParty",
        vendor == null ? null : Field("ID", vendor), Field("Name", seller.Name),
        Field("DefinedTradeContact", Field("PersonName", seller.Contact),
            Field("TelephoneUniversalCommunication", Field("CompleteNumber", seller.Phone)),
            Field("EmailURIUniversalCommunication", Field("URIID", seller.Email))),
        Address(seller.Address), Email(seller.Email), Registration(seller.VatId));
    private static XElement Buyer(InvoiceRoute route, string? customerVat) => Field("BuyerTradeParty",
        Field("ID", route.Party.Number), Field("Name", route.Party.Name), Address(route.Party.Address),
        Email(route.Email), customerVat == null ? null : Registration(customerVat));

    private static XElement Tax(TaxGroup group) => Field("ApplicableTradeTax",
        Field("CalculatedAmount", group.Tax), Field("TypeCode", "VAT"),
        group.LegalText == null ? null : Field("ExemptionReason", group.LegalText),
        Field("BasisAmount", group.Net), Field("CategoryCode", group.Category),
        group.Category == "AE" ? Field("ExemptionReasonCode", "VATEX-EU-AE") : null,
        Field("RateApplicablePercent", group.Rate));

    private static XElement Line(InvoiceLine row, int number, string rate, string category)
    {
        XElement Quantity(string name) => Field(name, new XAttribute("unitCode", row.UnitCode), row.Quantity);
        return Field("IncludedSupplyChainTradeLineItem",
            Field("AssociatedDocumentLineDocument", Field("LineID", number.ToString(CultureInfo.InvariantCulture))),
            Field("SpecifiedTradeProduct", Field("Name", row.Name)),
            Field("SpecifiedLineTradeAgreement", Field("NetPriceProductTradePrice",
                Field("ChargeAmount", row.Net), Quantity("BasisQuantity"))),
            Field("SpecifiedLineTradeDelivery", Quantity("BilledQuantity")),
            Field("SpecifiedLineTradeSettlement",
                Field("ApplicableTradeTax", Field("TypeCode", "VAT"), Field("CategoryCode", category),
                    Field("RateApplicablePercent", rate)),
                Field("SpecifiedTradeSettlementLineMonetarySummation", Field("LineTotalAmount", row.Net))));
    }

    public static byte[] Write(InvoiceRecord record)
    {
        var terms = record.Terms;
        var route = terms.Route;
        var seller = terms.Rule.Seller;
        var stage = terms.Settlement;
        var totals = terms.Totals;
        if (route.Kind != "b2b" || string.IsNullOrWhiteSpace(route.BuyerReference)) throw Invalid();
        var note = "Testbeleg · " + terms.Subject + (terms.Note == null ? "" : " · " + terms.Note);
        TaxGroup[] groups = terms.Tax?.Groups ?? [new("S", totals.Rate, totals.Net, totals.Tax, null)];
        if (groups[0].LegalText != null) note += " · " + groups[0].LegalText;
        if (stage != null) note += " · " + string.Join(" · ", ProgressRules.Statement(terms));
        var lines = ProgressRules.Lines(terms).Select((row, i) => Line(row, i + 1,
            terms.Tax == null ? totals.Rate :
                (terms.Tax.Selection.Lines[i].BasisPoints / 100m).ToString(CultureInfo.InvariantCulture), groups[0].Category));
        var agreement = Field("ApplicableHeaderTradeAgreement",
            Field("BuyerReference", route.BuyerReference),
            Seller(seller, route.VendorNumber), Buyer(route, terms.Tax?.Selection.Reverse?.VatId),
            Field("SellerOrderReferencedDocument", Field("IssuerAssignedID", terms.Order.Number)),
            terms.OrderReference == null ? null : Field("BuyerOrderReferencedDocument", Field("IssuerAssignedID", terms.OrderReference)));
        var delivery = Field("ApplicableHeaderTradeDelivery", stage?.Kind == "advance" ? null :
            Field("ActualDeliverySupplyChainEvent", Date("OccurrenceDateTime", terms.ServiceDate)));
        var settlement = Field("ApplicableHeaderTradeSettlement",
            Field("PaymentReference", record.Number), Field("InvoiceCurrencyCode", "EUR"),
            Field("SpecifiedTradeSettlementPaymentMeans", Field("TypeCode", "58"),
                Field("PayeePartyCreditorFinancialAccount", Field("IBANID", seller.Iban), Field("AccountName", seller.Name))),
            groups.Select(Tax),
            stage?.Kind == "advance" ? Field("BillingSpecifiedPeriod", Date("StartDateTime", terms.ServiceDate),
                Date("EndDateTime", terms.ServiceDate)) : null,
            Field("SpecifiedTradePaymentTerms",
                PaymentRules.StructuredTerms(record) is { } plan ? Field("Description", plan) : null,
                Date("DueDateDateTime", record.DueOn)),
            Field("SpecifiedTradeSettlementHeaderMonetarySummation",
                Field("LineTotalAmount", totals.Net), Field("TaxBasisTotalAmount", totals.Net),
                Field("TaxTotalAmount", new XAttribute("currencyID", "EUR"), totals.Tax),
                Field("GrandTotalAmount", totals.Gross),
                stage == null ? null : Field("TotalPrepaidAmount", stage.CreditGross),
                Field("DuePayableAmount", totals.Payable)),
            stage?.Previous.Select(item => Field("InvoiceReferencedDocument", Field("IssuerAssignedID", item.Number),
                Date("FormattedIssueDateTime", item.IssuedOn, true))));
        var invoice = new XElement(Rsm + "CrossIndustryInvoice",
            new XAttribute(XNamespace.Xmlns + "rsm", Rsm), new XAttribute(XNamespace.Xmlns + "ram", Ram),
            new XAttribute(XNamespace.Xmlns + "udt", Udt), new XAttribute(XNamespace.Xmlns + "qdt", Qdt),
            new XElement(Rsm + "ExchangedDocumentContext",
                Field("GuidelineSpecifiedDocumentContextParameter", Field("ID", Guideline))),
            new XElement(Rsm + "ExchangedDocument", Field("ID", record.Number),
                Field("TypeCode", stage?.Kind is "instalment" or "partial" ? "326" : "380"),
                Date("IssueDateTime", record.IssuedOn), Field("IncludedNote", Field("Content", note))),
            new XElement(Rsm + "SupplyChainTradeTransaction", lines, agreement, delivery, settlement));
        return Encoding.UTF8.GetBytes(invoice.ToString(SaveOptions.DisableFormatting));
    }
}
