using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CraftOS.Sales;
using CraftOS.Sales.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class UnnumberedQuoteTests
{
    // Frozen synthetic Sales JSON from the UUID-only contract at fd07ddca.
    // These are the persisted bytes, not the camelCase HTTP representation.
    private static readonly string Create = """
        {"RequestId":"00000000-0000-4000-8000-000000000001","CompanyId":"00000000-0000-4000-8000-000000000002",
        "CustomerId":"00000000-0000-4000-8000-000000000003","CustomerRevision":1,"Issued":"2026-12-01",
        "ValidUntil":"2026-12-31","Currency":"EUR","German":{"FormId":"00000000-0000-4000-8000-000000000004",
        "Edition":1,"Title":"Bad","Message":null},"English":null,"Variants":[{"Name":"Basis","EnglishName":null,
        "Items":[{"Kind":"fixed","Group":null,"Selected":true,"Name":"Ventil","EnglishName":null,
        "Quantity":"2","Unit":"Stk","UnitNet":"20","Assembly":null,"EstimateId":null,"Package":null,"EnglishPackage":null}]}]}
        """.ReplaceLineEndings("");

    private static readonly string Revision = """
        {"RequestId":"00000000-0000-4000-8000-000000000009","CompanyId":"00000000-0000-4000-8000-000000000002",
        "BaseRevision":1,"Reason":"Frist","ValidUntil":"2027-01-15","Changes":[],"Letters":null}
        """.ReplaceLineEndings("");

    private static readonly string Original = """
        {"Id":"00000000-0000-4000-8000-000000000005","Revision":1,"CompanyId":"00000000-0000-4000-8000-000000000002",
        "Customer":{"Id":"00000000-0000-4000-8000-000000000003","Revision":1,"Number":"K-1","Name":"Nord","Addresses":[]},
        "Issued":"2026-12-01","ValidUntil":"2026-12-31","Currency":"EUR",
        "German":{"FormId":"00000000-0000-4000-8000-000000000004","Edition":1,"Brand":"Werk","Color":"teal",
        "Logo":null,"Company":"Firma","Header":"Kiel","Recipient":"Nord","Title":"Bad","Introduction":"Hallo"},
        "English":null,"Variants":[{"Id":"00000000-0000-4000-8000-000000000006","Name":"Basis","EnglishName":null,
        "Items":[{"Id":"00000000-0000-4000-8000-000000000007","Kind":"fixed","Group":null,"Selected":true,
        "Name":"Ventil","EnglishName":null,"Quantity":"2","Unit":"Stk","UnitNet":"20","Net":"40.00",
        "Assembly":null,"EstimateId":null,"Package":null,"EnglishPackage":null}],"Packages":[],"Net":"40.00"}],
        "ActorId":"00000000-0000-4000-8000-000000000008","OccurredAt":"2026-12-01T10:00:00Z","State":"draft"}
        """.ReplaceLineEndings("");

    private static readonly string Publication = """
        {"Id":"00000000-0000-4000-8000-000000000005","Revision":1,"Language":"de","Currency":"EUR",
        "Issued":"2026-12-01","ValidUntil":"2026-12-31","Title":"Bad","Company":"Firma","Header":"Kiel",
        "Brand":"Werk","Color":"teal","Logo":null,"Recipient":"Nord","Introduction":"Hallo",
        "Variants":[{"Id":"00000000-0000-4000-8000-000000000006","Name":"Basis","Net":"40.00",
        "Declaration":"Ich nehme das Angebot \u201EBad\u201C, Stand 1, in der Variante \u201EBasis\u201C f\u00FCr 40,00 EUR netto an.",
        "Items":[{"Id":"00000000-0000-4000-8000-000000000007","Name":"Ventil","Kind":"fixed","Group":null,
        "Selected":true,"Quantity":"2","Unit":"Stk","UnitNet":"20","Net":"40.00","Package":null}],"Packages":[]}]}
        """.ReplaceLineEndings("");

    private static readonly DateTime Now = new(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void OriginalRequestBytesRemainStableForCreateAndRevisionReplay()
    {
        var create = JsonSerializer.Deserialize<NewQuote>(Create)!;
        QuoteRules.Validate(create);
        Assert.Equal(Encoding.UTF8.GetBytes(Create), JsonSerializer.SerializeToUtf8Bytes(create));

        var id = JsonSerializer.Deserialize<QuoteView>(Original)!.Id;
        var input = JsonSerializer.Deserialize<ReviseQuote>(Revision)!;
        var envelope = "{\"id\":\"00000000-0000-4000-8000-000000000005\",\"input\":" + Revision + "}";
        Assert.Equal(Encoding.UTF8.GetBytes(envelope), JsonSerializer.SerializeToUtf8Bytes(new { id, input }));
    }

    [Fact]
    public void ExtendingTheTermPreservesTheUnnumberedSnapshotAndCustomerNumber()
    {
        var source = JsonSerializer.Deserialize<QuoteView>(Original)!;
        var change = JsonSerializer.Deserialize<ReviseQuote>(Revision)!;
        var revised = QuoteRevisions.Apply(source, change, source.ActorId, Now);

        Assert.Equal(Original, JsonSerializer.Serialize(source));
        var expected = Original.Replace("\"Revision\":1,\"CompanyId\"", "\"Revision\":2,\"CompanyId\"")
            .Replace("2026-12-31", "2027-01-15").Replace("2026-12-01T10", "2026-12-02T10");
        Assert.Equal(expected, JsonSerializer.Serialize(revised));
    }

    [Fact]
    public void OldPublicationStillMatchesAcceptanceAndOrderSource()
    {
        var source = JsonSerializer.Deserialize<QuoteView>(Original)!;
        var tenant = Guid.NewGuid();
        var user = Guid.NewGuid();
        var release = new ReleaseQuote(source.CompanyId, 1, source.Customer.Id, user, "de", "Geprüft");
        var published = QuoteApprovalRules.Publish(source, release, Now);
        Assert.Equal(Publication, JsonSerializer.Serialize(published));

        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Publication)));
        var portal = new PortalQuote(Guid.NewGuid(), digest, JsonSerializer.Deserialize<PublishedQuote>(Publication)!, false);
        var variant = Assert.Single(source.Variants);
        var input = new AcceptQuote(source.Id, 1, variant.Id, digest, "EUR", "40.00", true, "Kim Nord", null);
        var acceptance = QuoteApprovalRules.Sign(tenant, source.CompanyId, source.Customer.Id, user, portal, input, Now);
        var order = OrderAgreement.FromVerifiedProof(tenant, source, new(portal.Offer, acceptance));

        Assert.Equal((source.Id, 1L, variant.Id), (order.Id, order.Revision, order.VariantId));
        Assert.Equal((portal.ReleaseId, acceptance.Id, digest), (order.ReleaseId, order.AcceptanceId, order.Digest));
        Assert.Equal(Assert.Single(variant.Items).Id, Assert.Single(order.Selected).Id);
        Assert.Equal("K-1", order.Customer.Number);
    }
}
