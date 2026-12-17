using System.Data;
using CraftOS.Sales.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Sales.Infrastructure;

public sealed partial class QuoteService : IAcceptedOffers
{
    public async Task<AcceptedOffer> OrderSource(Guid tenantId, Guid companyId, Guid id, long revision,
        CancellationToken ct)
    {
        var quote = await Find(tenantId, companyId, id, revision, "sales.quote.read", ct);
        return await Scope<AcceptedOffer>(tenantId, companyId, "sales.quote.read", async actor =>
        {
            if (!actor.Can("projects.orders.read")) throw Forbidden();
            var release = await Releases(tenantId, companyId, id, revision).Include(r => r.Decision)
                .SingleOrDefaultAsync(ct);
            if (release?.Decision?.State != "accepted") throw Conflict();
            return OrderAgreement.FromVerifiedProof(tenantId, quote, QuoteEvidence.Verify(release, seal));
        }, ct, IsolationLevel.RepeatableRead);
    }
}
