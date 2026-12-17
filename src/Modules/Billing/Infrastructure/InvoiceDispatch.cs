using CraftOS.Billing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing.Infrastructure;

public sealed partial class InvoiceLedger
{
    private async Task Automatic(IssuedInvoice issued, CancellationToken ct)
    {
        if (Decode<InvoiceRecord>(issued.Content).Terms.Rule.AutoDispatch)
            await Dispatch(issued.TenantId, issued.CompanyId, issued.Id, new(issued.Digest, true), ct);
    }

    private async Task<InvoiceEvidence> Inspect(Guid tenant, Guid company, Guid invoice, CancellationToken ct) =>
        (await Evidence(tenant, company, Documents(tenant, company).Where(r => r.Id == invoice), ct))
            .SingleOrDefault() ?? throw Missing();

    public async Task<InvoiceEvidence> Dispatch(Guid tenant, Guid company, Guid invoice, DispatchInvoice input,
        CancellationToken ct)
    {
        if (!input.Confirmed) throw Invalid();
        await Check(tenant, company, "dispatch", ct);
        var prior = await Scope(tenant, company, "read", _ => Inspect(tenant, company, invoice, ct), ct);
        if (input.Digest != prior.Digest) throw Conflict();
        if (prior.Attempts.LastOrDefault()?.Status == "received") return prior;
        var party = await sources.DeliveryParty(tenant, prior.Document.Terms.Order.CustomerId, ct);
        return await Scope(tenant, company, "dispatch", async actor =>
        {
            var current = await Inspect(tenant, company, invoice, ct);
            if (current.Digest != input.Digest) throw Conflict();
            if (current.Attempts.LastOrDefault()?.Status == "received") return current;
            if (current.Receipt == null && await Documents(tenant, company)
                .AnyAsync(r => r.SourceId == invoice && r.Purpose == "cancellation", ct)) throw Conflict();
            var route = current.Document.Terms.Route;
            var expected = route.Channel == "test-bund" ? route.BuyerReference : route.Email;
            var valid = party != null && party == route.Party && (await Match(tenant, company, party, ct)).Route == route;
            if (current.Receipt is { } receipt && (receipt.Digest != current.Digest ||
                receipt.Channel != route.Channel || receipt.Destination != expected)) throw Unavailable();
            var outcome = mailbox.Outcome(valid, current.Receipt != null, current.Attempts.Length);
            var now = Now();
            if (current.Receipt == null && outcome is "received" or "receipt_pending")
            {
                var original = await Documents(tenant, company).Where(r => r.Id == invoice)
                    .Select(r => r.Original).SingleAsync(ct);
                if (Hash(original) != current.Digest) throw Unavailable();
                db.Add(new TestEnvelope(tenant, company, invoice, Guid.CreateVersion7(), route.Channel, expected,
                    current.Digest, original, actor.UserId, now));
            }
            db.Add(new DispatchAttempt(tenant, company, invoice, current.Attempts.Length + 1, outcome, actor.UserId, now));
            await db.SaveChangesAsync(ct);
            return await Inspect(tenant, company, invoice, ct);
        }, ct);
    }
}
