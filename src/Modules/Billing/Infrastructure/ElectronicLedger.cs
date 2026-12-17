using System.Text.Json;
using CraftOS.Billing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing.Infrastructure;

public sealed partial class InvoiceLedger
{
    private IQueryable<ElectronicCopy> Formats(Guid tenant, Guid company) => db.Set<ElectronicCopy>().AsNoTracking()
        .Where(r => r.TenantId == tenant && r.CompanyId == company);
    private IQueryable<IncomingInvoice> Received(Guid tenant, Guid company) => db.Set<IncomingInvoice>().AsNoTracking()
        .Where(r => r.TenantId == tenant && r.CompanyId == company);
    private IQueryable<PurchaseHandoff> Transfers(Guid tenant, Guid company) => db.Set<PurchaseHandoff>().AsNoTracking()
        .Where(r => r.TenantId == tenant && r.CompanyId == company);

    public async Task<ElectronicFormat> ConvertInvoice(Guid tenant, Guid company, Guid invoice,
        PrepareElectronicCopy request, CancellationToken ct)
    {
        if (!request.Confirmed || request.Profile != ElectronicRules.Hybrid) throw Invalid();
        await Check(tenant, company, "format", ct);
        var (source, existing) = await Scope(tenant, company, "read", async _ =>
        {
            var original = await Documents(tenant, company).SingleOrDefaultAsync(r => r.Id == invoice, ct) ?? throw Missing();
            var issued = await Formats(tenant, company).SingleOrDefaultAsync(r => r.InvoiceId == invoice, ct);
            return (original, issued);
        }, ct);
        if (source.Digest != request.Digest) throw Conflict();
        if (existing != null)
        {
            if (Hash(existing.Original) != existing.Digest) throw Unavailable();
            return new(existing.Profile, existing.Digest, existing.XmlDigest, existing.ActorId, existing.OccurredAt);
        }
        var record = Decode<InvoiceRecord>(source.Content);
        if (source.Format != "ubl" || record.Terms.Route.Kind != "b2b" || record.Terms.Correction != null) throw Invalid();
        if (Hash(source.Original) != source.Digest || record.Id != invoice || record.Number != source.Number) throw Unavailable();
        var customer = record.Terms.Route.Party.Name;
        var original = ElectronicRules.Inspect("ubl", source.Original, customer).Invoice;
        var xml = CiiInvoice.Write(record);
        var converted = ElectronicRules.Inspect("zugferd", xml, customer).Invoice;
        if (original == null || converted == null || Digest(original) != Digest(converted) ||
            original.Number != record.Number || original.Payable != record.Terms.Totals.Payable) throw Invalid();

        // Rendering and the offline processor must not hold either a database transaction or the company lock.
        var pdf = await electronic.Pack(printer.Print(record, true), xml, ct);
        return await Scope<ElectronicFormat>(tenant, company, "format", async actor =>
        {
            var row = await Formats(tenant, company).SingleOrDefaultAsync(r => r.InvoiceId == invoice, ct);
            if (row == null)
            {
                if (await Documents(tenant, company).AnyAsync(r => r.SourceId == invoice && r.Purpose == "cancellation", ct))
                    throw Conflict();
                row = new ElectronicCopy(tenant, company, invoice, source.Number, ElectronicRules.Hybrid, Hash(pdf),
                    Hash(xml), pdf, actor.UserId, Now());
                db.Add(row);
                await db.SaveChangesAsync(ct);
            }
            return new(row.Profile, row.Digest, row.XmlDigest, row.ActorId, row.OccurredAt);
        }, ct);
    }

    public Task<InvoiceCopy> Hybrid(Guid tenant, Guid company, Guid invoice, CancellationToken ct) =>
        Scope<InvoiceCopy>(tenant, company, "read", async _ =>
        {
            var row = await Formats(tenant, company).SingleOrDefaultAsync(r => r.InvoiceId == invoice, ct) ?? throw Missing();
            if (Hash(row.Original) != row.Digest) throw Unavailable();
            return new(row.Original, "pdf", row.Number + "-ZUGFeRD", row.Digest);
        }, ct);

    private async Task<IncomingFile> Detail(Guid tenant, Guid company, IncomingInvoice row, CancellationToken ct)
    {
        var inspection = Decode<InvoiceInspection>(row.Content);
        if (row.Status != inspection.Status || row.Reason != inspection.Reason || Hash(row.Original) != row.Digest)
            throw Unavailable();
        var transfer = await Transfers(tenant, company).SingleOrDefaultAsync(r => r.IncomingId == row.Id, ct);
        return new(row.Id, row.Format, row.Original.Length, row.Digest, row.XmlDigest, row.Rules, row.ActorId,
            row.OccurredAt, inspection, transfer == null ? null : Decode<PurchaseReference>(transfer.Content));
    }

    public async Task<IncomingFile> Receive(Guid tenant, Guid company, ReceiveInvoice request, CancellationToken ct)
    {
        if (!request.Confirmed || request.Format is not ("ubl" or "zugferd") ||
            request.Original is not { Length: >= 8 and <= 4194304 } original ||
            request.Format == "ubl" && original.Length > 524288 ||
            (request.Format == "zugferd") != original.AsSpan().StartsWith("%PDF-"u8)) throw Invalid();
        var name = await gate.WithActor(tenant, actor => Task.FromResult(Authorize(actor, company, "receive")
            ? actor.Companies.Single(c => c.Id == company).Name : throw Forbidden()), ct);
        var digest = Hash(original);
        var xml = await electronic.Inspect(request.Format, original, ct);
        var inspection = ElectronicRules.Inspect(request.Format, xml, name);
        return await Scope(tenant, company, "receive", async actor =>
        {
            if (actor.Companies.Single(c => c.Id == company).Name != name) throw Conflict();
            var inbox = Received(tenant, company);
            var prior = await inbox.SingleOrDefaultAsync(r => r.Digest == digest, ct);
            if (prior != null)
            {
                if (prior.Format != request.Format) throw Conflict();
                return await Detail(tenant, company, prior, ct);
            }

            var bill = inspection.Invoice;
            var key = bill == null ? null : Digest(new { bill.Seller.VatId, Number = bill.Number.ToUpperInvariant() });
            if (key != null && await inbox.AnyAsync(r => r.BusinessKey == key, ct))
            {
                inspection = new(inspection.Profile, "rejected", "duplicate", null);
                key = null;
                bill = null;
            }
            var row = new IncomingInvoice(tenant, company, Guid.CreateVersion7(), request.Format, inspection.Status,
                inspection.Reason, key, bill?.Number, bill?.Seller.Name, bill?.Payable, digest, xml == null ? null : Hash(xml),
                original, JsonSerializer.Serialize(inspection), ElectronicRules.Version, actor.UserId, Now());
            db.Add(row);
            await db.SaveChangesAsync(ct);
            return await Detail(tenant, company, row, ct);
        }, ct);
    }

    public Task<IncomingPage> Inbox(Guid tenant, Guid company, Guid? after, CancellationToken ct) =>
        Scope<IncomingPage>(tenant, company, "incoming", async _ =>
        {
            if (after == Guid.Empty) throw Invalid();
            var inbox = Received(tenant, company);
            if (after is Guid cursor) inbox = inbox.Where(r => r.Id.CompareTo(cursor) < 0);
            var transfers = Transfers(tenant, company);
            var rows = await inbox.OrderByDescending(r => r.Id).Take(26).Select(r =>
                new IncomingSummary(r.Id, r.Format, r.Status, r.Reason, r.Seller, r.Number, r.Payable, r.OccurredAt,
                    transfers.Any(t => t.IncomingId == r.Id))).ToArrayAsync(ct);
            return new(rows.Take(25).ToArray(), rows.Length > 25 ? rows[24].Id : null);
        }, ct);

    public Task<IncomingFile> Incoming(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scope(tenant, company, "incoming", async _ =>
        {
            var row = await Received(tenant, company).SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw Missing();
            return await Detail(tenant, company, row, ct);
        }, ct);

    public Task<InvoiceCopy> IncomingOriginal(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scope<InvoiceCopy>(tenant, company, "archive", async _ =>
        {
            var row = await Received(tenant, company).SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw Missing();
            if (Hash(row.Original) != row.Digest) throw Unavailable();
            var format = row.Status == "checked" ? row.Format : "binary";
            return new(row.Original, format, "Eingang-" + id.ToString("N"), row.Digest);
        }, ct);

    public Task<PurchaseReference> Transfer(Guid tenant, Guid company, Guid id, TransferInvoice request, CancellationToken ct) =>
        Scope<PurchaseReference>(tenant, company, "transfer", async actor =>
        {
            if (!request.Confirmed || string.IsNullOrWhiteSpace(request.OrderReference)) throw Invalid();
            var row = await Received(tenant, company).SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw Missing();
            var detail = await Detail(tenant, company, row, ct);
            if (detail.Digest != request.Digest || row.Status != "checked" || detail.Inspection.Invoice is not { } bill ||
                request.OrderReference != bill.OrderReference || !string.Equals(bill.Buyer.Name,
                    actor.Companies.Single(c => c.Id == company).Name.Trim(), StringComparison.OrdinalIgnoreCase)) throw Conflict();
            if (detail.Transfer != null) return detail.Transfer;
            var item = new PurchaseReference(Guid.CreateVersion7(), id, row.Digest, request.OrderReference, bill.Seller.Name,
                bill.Number, bill.IssuedOn, bill.Gross, bill.Payable, actor.UserId, Now());
            db.Add(new PurchaseHandoff(tenant, company, item.Id, id, row.Status, row.Digest, JsonSerializer.Serialize(item),
                actor.UserId, item.TransferredAt));
            await db.SaveChangesAsync(ct);
            return item;
        }, ct);

    public Task<PurchasePage> Purchases(Guid tenant, Guid company, Guid? after, CancellationToken ct) =>
        Scope<PurchasePage>(tenant, company, "purchases", async _ =>
        {
            if (after == Guid.Empty) throw Invalid();
            var query = Transfers(tenant, company);
            if (after is Guid cursor) query = query.Where(r => r.Id.CompareTo(cursor) < 0);
            var rows = await query.OrderByDescending(r => r.Id).Take(26).Select(r => r.Content).ToArrayAsync(ct);
            var items = rows.Take(25).Select(Decode<PurchaseReference>).ToArray();
            return new(items, rows.Length > 25 ? items[^1].Id : null);
        }, ct);
}
