using System.Text.Json;
using CraftOS.Context;
using CraftOS.Sales;
using CraftOS.Sales.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class QuoteApprovalTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Tenant = Guid.NewGuid(), Company = Guid.NewGuid(), Customer = Guid.NewGuid(),
        Recipient = Guid.NewGuid();

    private static QuoteView Source()
    {
        var line = QuoteRules.Line(new("fixed", null, true, "Dienst", "Service", "2", "H", "80",
            null, Guid.NewGuid(), "Paket", "Bundle"), "Dienst", "H", 2m, 80m, null);
        var extra = line with { Id = Guid.NewGuid(), Kind = "optional", Selected = false, Name = "Zusatzleistung" };
        var variant = QuoteRules.Variant("Standard", "Basic", [line, extra]);
        var layout = new QuoteLayout(Guid.NewGuid(), 2, "Nord", "teal", null, "Firma", "Kiel", "Kunde", "Test", "Anrede");
        return new(Guid.NewGuid(), 2, Company, new(Customer, 7, "K-1", "Kunde", []), new(2026, 12, 17),
            new(2026, 12, 20), "EUR", layout, layout with { FormId = Guid.NewGuid(), Title = "Offer" },
            [variant, QuoteRules.Variant("Komfort", "Premium", [line, extra with { Selected = true }])],
            Guid.NewGuid(), Now.AddDays(-1));
    }

    private static ReleaseQuote Request() => new(Company, 2, Customer, Recipient, "de", "Geprüft");
    private static PortalQuote Example() => new(Guid.NewGuid(), new string('A', 64),
        QuoteApprovalRules.Publish(Source(), Request(), Now), false);
    private static AcceptQuote Input(PortalQuote quote) => new(quote.Offer.Id, 2, quote.Offer.Variants[0].Id,
        quote.Digest, "EUR", "160.00", true, "  Kim Nord  ", null);
    private static SignedAcceptance Sign(PortalQuote quote, AcceptQuote input) =>
        QuoteApprovalRules.Sign(Tenant, Company, Customer, Recipient, quote, input, Now);

    [Fact]
    public void PublicationContainsOnlyThePricedCustomerView()
    {
        var original = Source();
        var published = QuoteApprovalRules.Publish(original, Request() with { Language = "en" }, Now);
        Assert.Equal("Offer", published.Title);
        Assert.Equal(["Basic", "Premium"], published.Variants.Select(v => v.Name));
        Assert.Equal(["160.00", "320.00"], published.Variants.Select(v => v.Net));
        Assert.All(published.Variants, variant => Assert.Equal("Service", variant.Items[0].Name));
        var json = JsonSerializer.Serialize(published);
        foreach (var id in new[] { original.ActorId, original.German.FormId, original.English!.FormId,
                     original.Variants[0].Items[0].EstimateId!.Value, Customer, Company, Recipient })
            Assert.DoesNotContain(id.ToString(), json);
    }

    [Fact]
    public void InclusiveTermAndExactPartyAreMandatory()
    {
        var q = Source();
        var request = Request();
        Assert.True(QuoteApprovalRules.InTerm(q.Issued, q.ValidUntil, Now.AddDays(4).AddTicks(-1)));
        foreach (var time in new[] { Now.AddTicks(-1), Now.AddDays(4) })
            Assert.Throws<ModuleException>(() => QuoteApprovalRules.Publish(q, request, time));
        foreach (var other in new[] { request with { Revision = 1 }, request with { CustomerId = Guid.NewGuid() },
                     request with { CompanyId = Guid.NewGuid() }, request with { UserId = Guid.Empty },
                     request with { Language = "it" } })
            Assert.Throws<ModuleException>(() => QuoteApprovalRules.Publish(q, other, Now));
    }

    [Fact]
    public void NameAndOptionalDrawingBindToExactlyOnePricedChoice()
    {
        var quote = Example();
        var request = Input(quote);
        var result = Sign(quote, request);
        Assert.Equal("Kim Nord", result.SignedName);
        Assert.Null(result.Ink);
        Assert.Equal(quote.Offer.Variants[0].Items[0].Id, Assert.Single(result.Selected));
        Assert.Equal(Recipient, result.UserId);
        Assert.Equal(quote.ReleaseId, result.ReleaseId);
        Assert.Equal(quote.Digest, result.Digest);
        var premium = quote.Offer.Variants[1];
        var drawn = Sign(quote, request with { VariantId = premium.Id, Net = premium.Net,
            Ink = [[new(0, 0), new(640, 200)]] });
        Assert.Equal(premium.Declaration, drawn.Declaration);
        Assert.Equal(2, drawn.Selected.Length);
        Assert.Equal(new InkPoint(640, 200), drawn.Ink![0][1]);
    }

    [Fact]
    public void AStalePriceWrongRevisionOrMissingConsentCannotBeSigned()
    {
        var quote = Example();
        var input = Input(quote);
        foreach (var invalid in new[] { input with { Revision = 1 }, input with { QuoteId = Guid.NewGuid() },
                     input with { Confirmed = false }, input with { SignedName = "  " }, input with { SignedName = "A\nB" },
                     input with { SignedName = "\u202eMark" }, input with { Currency = "CHF" }, input with { Net = "1" },
                     input with { VariantId = quote.Offer.Variants[1].Id }, input with { VariantId = Guid.NewGuid() },
                     input with { Digest = new string('B', 64) } })
            Assert.Throws<ModuleException>(() => Sign(quote, invalid));
        Assert.Throws<ModuleException>(() => Sign(quote with { Accepted = true }, input));
        Assert.Throws<ModuleException>(() => QuoteApprovalRules.Sign(Tenant, Company, Customer, Recipient, quote,
            input, Now.AddDays(4)));
    }

    [Fact]
    public void DrawingIsBoundedGeometry()
    {
        var q = Example();
        foreach (InkPoint[][] ink in new InkPoint[][][] { [], [null!], [[]], [[new(1, 1)]],
                     [[new(1, 1), null!]], [[new(3, 5), new(3, 5)]], [[new(5, 0), new(5, 201)]],
                     [[new(-1, 0), new(1, 1)]], [[new(641, 1), new(12, 0)]],
                     [Enumerable.Range(0, 1601).Select(i => new InkPoint(i % 40, 35)).ToArray()],
                     Enumerable.Repeat<InkPoint[]>([new(0, 0), new(10, 10)], 33).ToArray() })
            Assert.Throws<ModuleException>(() => Sign(q, Input(q) with { Ink = ink }));
    }

    [Fact]
    public void OrderAgreementTransfersTheAcceptedSelectionWithoutTheSignature()
    {
        var source = Source();
        var release = new PortalQuote(Guid.NewGuid(), new string('A', 64),
            QuoteApprovalRules.Publish(source, Request() with { Language = "en" }, Now), false);
        var signed = Sign(release, Input(release) with { Ink = [[new(7, 8), new(10, 12)]] });
        var result = OrderAgreement.FromVerifiedProof(Tenant, source, new(release.Offer, signed));
        Assert.Equal("Offer", result.Title);
        Assert.Equal("Basic", result.Variant);
        Assert.Equal("Service", Assert.Single(result.Selected).Name);
        Assert.Equal("160.00", result.Net);
        Assert.Equal("Bundle", Assert.Single(result.Packages).Name);
        Assert.Equal(source.Customer, result.Customer);
        Assert.Equal(signed.Id, result.AcceptanceId);
        var json = JsonSerializer.Serialize(result);
        foreach (var value in new[] { "SignedName", "Ink", "Kim Nord", Recipient.ToString(), "EstimateId", "Assembly" })
            Assert.DoesNotContain(value, json);
    }

    [Fact]
    public void AgreementRejectsAReplacementDraftOrMismatchedPartyAndPrice()
    {
        var source = Source();
        var release = new PortalQuote(Guid.NewGuid(), new string('A', 64),
            QuoteApprovalRules.Publish(source, Request(), Now), false);
        var signed = Sign(release, Input(release));
        var proof = new AcceptanceProof(release.Offer, signed);
        foreach (var wrong in new[] { source with { Id = Guid.NewGuid() }, source with { Revision = 3 },
            source with { CompanyId = Guid.NewGuid() }, source with { Customer = source.Customer with { Id = Guid.NewGuid() } } })
            Assert.Throws<ModuleException>(() => OrderAgreement.FromVerifiedProof(Tenant, wrong, proof));
        foreach (var other in new[] { signed with { Selected = [] }, signed with { Net = "159.99" },
            signed with { Currency = "GBP" }, signed with { TenantId = Guid.NewGuid() } })
            Assert.Throws<ModuleException>(() => OrderAgreement.FromVerifiedProof(Tenant, source, new(release.Offer, other)));
        var renamed = release.Offer with { Title = "A later offer" };
        Assert.Throws<ModuleException>(() => OrderAgreement.FromVerifiedProof(Tenant, source, new(renamed, signed)));
    }
}
