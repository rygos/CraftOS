using System.Globalization;
using System.Text.Json;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing.Infrastructure;

public sealed partial class InvoiceLedger
{
    private static Guid Replay(InvoiceStep first, string digest) =>
        Content(first).RequestDigest == digest ? first.FileId : throw Conflict();

    public async Task<FileState> Create(Guid tenant, Guid company, NewInvoice input, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.Draft is not { } draft ||
            draft.CustomerId == Guid.Empty || draft.OrderId == Guid.Empty) throw Invalid();
        await Check(tenant, company, "draft", ct);
        var digest = Digest(input);
        Task<InvoiceStep?> Prior(ModuleActor actor) => Steps(tenant, company)
            .SingleOrDefaultAsync(r => r.ActorId == actor.UserId && r.RequestId == input.RequestId, ct);
        if (await Scope(tenant, company, "read", Prior, ct) is { } first)
            return await Read(tenant, company, Replay(first, digest), ct);

        var source = await sources.Load(tenant, company, draft.CustomerId, draft.OrderId, ct);
        var id = await Scope(tenant, company, "draft", async actor =>
        {
            if (await Prior(actor) is { } prior) return Replay(prior, digest);
            if (await Steps(tenant, company).AnyAsync(r => r.OrderId == draft.OrderId, ct)) throw Conflict();
            var terms = await Prepare(tenant, company, source, draft, actor, ct);
            var fileId = Guid.CreateVersion7();
            Append(tenant, company, fileId, 1, input.RequestId, "draft", "draft",
                new(terms, actor.UserId, 1, digest, null, null), actor.UserId, Now());
            await db.SaveChangesAsync(ct);
            return fileId;
        }, ct);
        return await Read(tenant, company, id, ct);
    }

    private static void Expect(InvoiceStep row, long revision, string? digest)
    {
        if (row.Revision != revision || row.Digest != digest) throw Conflict();
    }

    private static bool IssuanceReplay(InvoiceStep row, InvoiceAction input, Guid actor) =>
        input.Action == "issue" && row.Kind == "issue" && row.Revision - 1 == input.Revision &&
        row.Digest == input.Digest && row.ActorId == actor;

    private async Task<(BillableOrder Order, BillParty Party)> Recheck(Guid tenant, Guid company, InvoiceStep row,
        CancellationToken ct) => await sources.Load(tenant, company, row.CustomerId, row.OrderId, ct);

    private async Task ValidateSource(Guid tenant, Guid company, InvoiceTerms terms,
        (BillableOrder Order, BillParty Party) source, ModuleActor actor, bool activation, CancellationToken ct)
    {
        var match = await Match(tenant, company, source.Party, ct);
        if (!match.Current || match.Route != terms.Route || Digest(source.Order) != Digest(terms.Order)) throw Conflict();
        if (activation && await Applicable(tenant, company, terms.ServiceDate, actor, ct) != terms.Rule) throw Conflict();
    }

    public async Task<FileState> Revise(Guid tenant, Guid company, Guid id, InvoiceAction input, CancellationToken ct)
    {
        if (!input.Confirmed || input.Action is not ("edit" or "submit" or "approve" or "reject" or "issue" or "pause" or "resume") ||
            (input.Action == "edit") != (input.Draft != null)) throw Invalid();
        var action = input.Action;
        await Check(tenant, company, action, ct);
        var before = await Scope(tenant, company, "read", async actor =>
        {
            var row = await Latest(tenant, company, id, ct);
            if (IssuanceReplay(row, input, actor.UserId)) return null;
            Expect(row, input.Revision, input.Digest);
            return row;
        }, ct);
        if (before == null) return await Read(tenant, company, id, ct);
        var source = action is "pause" or "reject" || Content(before).Terms.Correction?.Kind == "cancellation" ? ((BillableOrder Order, BillParty Party)?)null :
            await Recheck(tenant, company, before, ct);
        var issued = await Scope<IssuedInvoice?>(tenant, company, action, async actor =>
        {
            var row = await Latest(tenant, company, id, ct);
            if (IssuanceReplay(row, input, actor.UserId)) return null;
            Expect(row, input.Revision, input.Digest);
            var data = Content(row);
            var rights = Rights(actor);
            var correction = data.Terms.Correction;
            var credit = correction?.Kind == "cancellation";
            if (correction != null && action is "issue" or "submit" && !rights.Correct) throw Forbidden();
            var now = Now();
            var next = row.Revision + 1;
            var plan = data.Terms.Months != 0;
            var reason = action is "approve" or "reject" or "pause" or "resume" ?
                Text(input.Reason, 300) : Optional(input.Reason, 300);
            string status;
            if (action is "submit" or "approve" or "issue" or "resume")
            {
                // A cancellation reverses the signed-off terms, even after the underlying rule has changed.
                if (!credit) await ValidateSource(tenant, company, data.Terms, source!.Value, actor, action != "resume", ct);
                if (data.Terms.Settlement is { } stage &&
                    (await Progress(tenant, company, id, data.Terms, ct)).Digest != stage.BalanceDigest) throw Conflict();
            }
            switch (action)
            {
                case "edit":
                    if (correction != null || row.Status == "active" || row.Status == "issued" &&
                        (data.Terms.Settlement == null || data.Terms.Settlement.Kind == "final")) throw Conflict();
                    if (data.Terms.Plan != null && !rights.ManagePayments) throw Forbidden();
                    if (plan && !rights.Plans || data.Terms.Tax != null && !rights.AssessTax) throw Forbidden();
                    if (data.Terms.Tax != null && input.Draft!.Tax == null && reason == null) throw Invalid();
                    var terms = await Prepare(tenant, company, source!.Value, input.Draft!, actor, ct, id);
                    if (await Documents(tenant, company).AnyAsync(r => r.FileId == id, ct) &&
                        (data.Terms.Settlement != null ? terms.Settlement == null :
                            terms.Months != data.Terms.Months || terms.ServiceDate != data.Terms.ServiceDate)) throw Conflict();
                    data = data with { Terms = terms, PreparedBy = actor.UserId, DraftRevision = next, Approval = null };
                    status = "draft";
                    break;
                case "submit":
                    if (row.Status != "draft") throw Conflict();
                    if (plan && !rights.Plans) throw Forbidden();
                    status = "submitted";
                    break;
                case "approve" or "reject":
                    if (row.Status != "submitted") throw Conflict();
                    if (actor.UserId == data.PreparedBy || actor.UserId == row.ActorId) throw Forbidden();
                    data = data with { Approval = action == "approve" ?
                        new(row.Revision, row.Digest, actor.UserId, now, reason!) : null };
                    status = action == "approve" ? "approved" : "rejected";
                    break;
                case "issue":
                    if (row.Status != "approved" && (row.Status != "draft" || data.Terms.Rule.ApprovalRequired || plan))
                        throw Conflict();
                    if (row.Status == "approved" && (data.Approval == null || data.Approval.Digest != row.Digest ||
                        data.Approval.Revision != row.Revision - 1)) throw Conflict();
                    if (actor.UserId == data.Approval?.ActorId || plan && !rights.Plans) throw Forbidden();
                    if (!plan && (data.Terms.Settlement?.Kind == "advance" ?
                        data.Terms.ServiceDate < Day(now) : data.Terms.ServiceDate > Day(now))) throw Conflict();
                    status = plan ? "active" : credit ? "cancelled" : "issued";
                    break;
                case "pause" when row.Status == "active":
                    status = "paused";
                    break;
                case "resume" when row.Status == "paused":
                    status = "active";
                    break;
                default: throw Conflict();
            }
            var step = Append(tenant, company, id, next, null, action, status, data with { Reason = reason }, actor.UserId, now);
            IssuedInvoice? document = null;
            if (status is "issued" or "cancelled")
                document = Issue(step, data.Terms, data.Approval, await LastSequence(tenant, company, ct) + 1, actor, now);
            await db.SaveChangesAsync(ct);
            return document;
        }, ct);
        if (issued != null) await Automatic(issued, ct);
        return await Read(tenant, company, id, ct);
    }

    private IssuedInvoice Issue(InvoiceStep row, InvoiceTerms terms, InvoiceReview? approval, long sequence,
        ModuleActor actor, DateTime at)
    {
        if (terms.Rule.AutoDispatch && !Rights(actor).Dispatch) throw Forbidden();
        var date = Day(at);
        var number = "RE-" + date.ToString("yyyy", CultureInfo.InvariantCulture) + "-" +
            sequence.ToString("D6", CultureInfo.InvariantCulture);
        var record = new InvoiceRecord(Guid.CreateVersion7(), number, sequence, row.FileId, row.Revision,
            date, terms.Correction?.Kind == "cancellation" ? date : PaymentRules.Due(terms, date),
            terms, approval, actor.UserId, at);
        var pdf = terms.Route.Kind == "b2c";
        var original = pdf ? printer.Print(record) : UblInvoice.Write(record);
        if (original.Length is 0 or > 8388608) throw Invalid();
        var invoice = new IssuedInvoice(row.TenantId, row.CompanyId, record.Id, row.FileId, row.Revision,
            row.OrderId, terms.Months > 0 ? "recurring" : terms.Correction?.Kind ?? terms.Settlement?.Kind ?? "standard",
            terms.ServiceDate, sequence, number,
            JsonSerializer.Serialize(record), pdf ? "pdf" : "ubl", original, Hash(original), actor.UserId, at, terms.Correction?.Source.Id);
        db.Add(invoice);
        return invoice;
    }

    public async Task<FileState> Run(Guid tenant, Guid company, Guid id, InvoiceTrigger input, CancellationToken ct)
    {
        if (!input.Confirmed) throw Invalid();
        await Check(tenant, company, "run", ct);
        var before = await Scope(tenant, company, "read", _ => Latest(tenant, company, id, ct), ct);
        Expect(before, input.Revision, input.Digest);
        if (before.Status != "active") throw Conflict();
        var source = await Recheck(tenant, company, before, ct);
        var issued = await Scope(tenant, company, "run", async actor =>
        {
            var row = await Latest(tenant, company, id, ct);
            Expect(row, input.Revision, input.Digest);
            var data = Content(row);
            if (row.Status != "active" || data.Terms.Months == 0 || data.Approval?.Digest != row.Digest) throw Conflict();
            if (actor.UserId == data.Approval.ActorId) throw Forbidden();
            await ValidateSource(tenant, company, data.Terms, source, actor, false, ct);
            var now = Now();
            var cursor = await Documents(tenant, company).CountAsync(r => r.FileId == id, ct);
            var sequence = await LastSequence(tenant, company, ct);
            var batch = new List<IssuedInvoice>();
            while (batch.Count < 12 && Next(data.Terms, cursor++) is DateOnly date && date <= Day(now))
            {
                var rule = await Applicable(tenant, company, date, actor, ct);
                var terms = InvoiceTax.ForPeriod(data.Terms, rule, date);
                batch.Add(Issue(row, terms, data.Approval, ++sequence, actor, now));
            }
            await db.SaveChangesAsync(ct);
            return batch;
        }, ct);
        foreach (var document in issued) await Automatic(document, ct);
        return await Read(tenant, company, id, ct);
    }
}
