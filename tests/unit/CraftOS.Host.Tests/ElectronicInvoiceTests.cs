using System.Text;
using System.Xml.Linq;
using CraftOS.Billing;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed partial class BillingTests
{
    private static InvoiceRecord ElectronicExample() => new(Guid.NewGuid(), "RE-2028-000041", 41,
        Guid.NewGuid(), 3, Start, Start.AddDays(30), Plan() with { OrderReference = "Bestellung 28-14" },
        null, Actor, DateTime.UnixEpoch);

    [Fact]
    public void ElectronicProfilesAgreeOnEveryReadFieldAndKeepInternalMetadataPrivate()
    {
        var record = ElectronicExample();
        var ubl = UblInvoice.Write(record);
        var cii = CiiInvoice.Write(record);
        var first = ElectronicRules.Inspect("ubl", ubl, "Beispiel");
        var second = ElectronicRules.Inspect("zugferd", cii, "Beispiel");
        Assert.Equal(ElectronicRules.Ubl, first.Profile);
        Assert.Equal(ElectronicRules.Hybrid, second.Profile);
        Assert.Equal("checked", first.Status);
        Assert.Equal("checked", second.Status);
        Assert.Equal(InvoiceRules.Digest(first.Invoice), InvoiceRules.Digest(second.Invoice));
        var bill = Assert.IsType<ReceivedInvoice>(second.Invoice);
        Assert.Equal("Bestellung 28-14", bill.OrderReference);
        Assert.Equal("12.50", bill.Payable);
        Assert.Equal("3", Assert.Single(bill.Lines).Basis);
        Assert.Equal("2.00", Assert.Single(bill.Groups).Tax);
        foreach (var bytes in new[] { ubl, cii })
        {
            var text = Encoding.UTF8.GetString(bytes);
            Assert.DoesNotContain(record.Id.ToString(), text);
            Assert.DoesNotContain(record.Terms.Rule.Evidence, text);
            Assert.DoesNotContain(Actor.ToString(), text);
        }
    }

    [Theory]
    [InlineData("b2c", "K-1")]
    [InlineData("b2g", "04011000-1234512345-06")]
    [InlineData("b2b", " ")]
    public void HybridRequiresTheAgreedBusinessProfileAndBuyerReference(string kind, string reference)
    {
        var record = ElectronicExample();
        var terms = record.Terms;
        Assert.Throws<ModuleException>(() => CiiInvoice.Write(record with
        {
            Terms = terms with { Route = terms.Route with { Kind = kind, BuyerReference = reference } }
        }));
    }

    [Theory]
    [InlineData("ubl", "PayableAmount", "12.49", "amount")]
    [InlineData("ubl", "TaxInclusiveAmount", "12.500", "amount")]
    [InlineData("ubl", "InvoicedQuantity", "4", "amount")]
    [InlineData("ubl", "TaxAmount", "-2.00", "amount")]
    [InlineData("ubl", "BuyerReference", "", "required")]
    [InlineData("ubl", "CustomizationID", "nicht-unterstuetzt", "profile")]
    [InlineData("zugferd", "DuePayableAmount", "0.00", "amount")]
    [InlineData("zugferd", "ChargeAmount", "0.00", "amount")]
    [InlineData("zugferd", "BilledQuantity", "2.998", "amount")]
    [InlineData("zugferd", "ID", "urn:unsupported", "profile")]
    [InlineData("zugferd", "IBANID", "DE0000", "required")]
    public void InvalidFinancialOrProfileFieldsProduceAReasonAndNoProjection(string format, string element,
        string content, string reason)
    {
        var record = ElectronicExample();
        var raw = format == "ubl" ? UblInvoice.Write(record) : CiiInvoice.Write(record);
        var tree = XElement.Parse(Encoding.UTF8.GetString(raw));
        tree.Descendants().First(x => x.Name.LocalName == element).Value = content;
        var inspection = ElectronicRules.Inspect(format, Encoding.UTF8.GetBytes(tree.ToString()), "Beispiel");
        Assert.Equal(reason, inspection.Reason);
        Assert.Equal("rejected", inspection.Status);
        Assert.Null(inspection.Invoice);
    }

    [Fact]
    public void APricePerThreeUnitsMayRoundToTheSameCentForAFractionalQuantity()
    {
        var tree = XElement.Parse(Encoding.UTF8.GetString(CiiInvoice.Write(ElectronicExample())));
        tree.Descendants().Single(x => x.Name.LocalName == "BilledQuantity").Value = "2.999";
        var check = ElectronicRules.Inspect("zugferd", Encoding.UTF8.GetBytes(tree.ToString()), "Beispiel");
        var line = Assert.Single(Assert.IsType<ReceivedInvoice>(check.Invoice).Lines);
        Assert.Equal("2.999", line.Quantity);
        Assert.Equal("3", line.Basis);
        Assert.Equal("10.50", line.Net);
    }

    [Fact]
    public void OnlyThePermittedStructureAndRecipientCanBeDisplayed()
    {
        var data = UblInvoice.Write(ElectronicExample());
        Assert.Equal("receiver", ElectronicRules.Inspect("ubl", data, "Andere Firma").Reason);
        Assert.Equal("container", ElectronicRules.Inspect("zugferd", null, "Beispiel").Reason);
        Assert.Equal("profile", ElectronicRules.Inspect("zugferd", data, "Beispiel").Reason);
        var text = Encoding.UTF8.GetString(data);
        foreach (var invalid in new[]
        {
            "<!DOCTYPE Invoice>" + text,
            "<?xml-stylesheet type=\"text/xsl\" href=\"local.xsl\"?>" + text,
            "<broken>",
            new string(' ', 524289) + text,
            string.Concat(Enumerable.Repeat("<a>", 20)) + string.Concat(Enumerable.Repeat("</a>", 20))
        })
            Assert.Equal("syntax", ElectronicRules.Inspect("ubl", Encoding.UTF8.GetBytes(invalid), "Beispiel").Reason);
        var tree = XElement.Parse(text);
        tree.Add(new XElement(tree.Elements().Last()));
        var check = ElectronicRules.Inspect("ubl", Encoding.UTF8.GetBytes(tree.ToString()), "Beispiel");
        Assert.Equal("structure", check.Reason);
        Assert.Null(check.Invoice);
    }

    [Fact]
    public void ExtensionsAndUnconsumedContentAreNotIgnored()
    {
        var input = CiiInvoice.Write(ElectronicExample());
        foreach (var other in new[] { "<Extra/>", "<ID>42</ID>", "<Advice>Ungeprüft</Advice>" })
        {
            var tree = XElement.Parse(Encoding.UTF8.GetString(input));
            tree.Elements().First().Add(XElement.Parse(other));
            Assert.Equal("structure", ElectronicRules.Inspect("zugferd",
                Encoding.UTF8.GetBytes(tree.ToString()), "Beispiel").Reason);
        }
    }
}
