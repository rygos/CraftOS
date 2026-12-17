using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CraftOS.Sales.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Sales.Infrastructure;

internal static class QuoteEvidence
{
    internal static DateTime Timestamp(TimeProvider clock)
    {
        var utc = clock.GetUtcNow().UtcDateTime;
        return utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    internal static string Digest(string content) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    internal static PortalQuote Open(QuoteRelease row)
    {
        if (row.Decision?.State == "withdrawn") throw Missing();
        if (Digest(row.Publication) != row.Digest) throw Unavailable();
        var offer = JsonSerializer.Deserialize<PublishedQuote>(row.Publication) ?? throw Unavailable();
        if (offer.Id != row.QuoteId || offer.Revision != row.Revision || offer.Issued != row.Issued ||
            offer.ValidUntil != row.ValidUntil || offer.Language != row.Language) throw Unavailable();
        return new(row.Id, row.Digest, offer, row.Decision?.State == "accepted");
    }

    internal static AcceptanceProof Verify(QuoteRelease row, IQuoteSeal seal)
    {
        if (row.Decision is not { State: "accepted", ProtectedProof: { } ciphertext } decision) throw Missing();
        var offer = Open(row).Offer;
        var decoded = seal.Unprotect(row.TenantId, row.Id, row.UserId, ciphertext);
        var proof = JsonSerializer.Deserialize<SignedAcceptance>(decoded) ?? throw Unavailable();
        var variant = offer.Variants.SingleOrDefault(v => v.Id == proof.VariantId);
        if (variant is null || proof.TenantId != row.TenantId || proof.ReleaseId != row.Id ||
            proof.CompanyId != row.CompanyId || proof.CustomerId != row.CustomerId || proof.UserId != row.UserId ||
            proof.QuoteId != offer.Id || proof.Revision != offer.Revision || proof.Digest != row.Digest ||
            proof.AcceptedAt != decision.OccurredAt || proof.UserId != decision.ActorId ||
            proof.Language != offer.Language || proof.Declaration != variant.Declaration ||
            proof.Currency != offer.Currency || proof.Net != variant.Net || proof.Variant != variant.Name ||
            !proof.Selected.SequenceEqual(variant.Items.Where(i => i.Selected).Select(i => i.Id))) throw Unavailable();
        return new(offer, proof);
    }
}
