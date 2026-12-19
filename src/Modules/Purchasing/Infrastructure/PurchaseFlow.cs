using System.Text.Json;
using CraftOS.Context;
using CraftOS.Postgres;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.PurchaseRules;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice : IOrderExchange
{
    private sealed record Change(PurchaseEvent Event, PurchaseVersion? Version);

    public Task<PurchaseFile> Read(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scope(tenant, company, "orders", actor => Load(actor, company, id, ct), ct);

    private async Task<PurchaseFile> Load(ModuleActor actor, Guid company, Guid id, CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var order = await Rows<PurchaseOrder>(tenant, company).SingleOrDefaultAsync(o => o.Id == id, ct) ?? throw Missing();
        var rows = await Rows<PurchaseStep>(tenant, company).Where(s => s.OrderId == id)
            .OrderByDescending(s => s.Sequence).Select(s => s.Content).ToArrayAsync(ct);
        var changes = rows.Select(Decode<Change>).ToArray();
        var versions = changes.Select(c => c.Version).OfType<PurchaseVersion>().ToArray();
        if (versions.Length == 0) throw Unavailable();
        var delivery = await Rows<PurchaseEnvelope>(tenant, company).SingleOrDefaultAsync(e => e.OrderId == id, ct);
        var envelope = delivery is null ? null : new PurchaseTransmission(delivery.Reference, delivery.Revision,
            delivery.Recipient, delivery.Digest, delivery.Payload, delivery.OccurredAt);
        return new(id, order.Number, company, versions, changes.Select(c => c.Event).ToArray(), envelope,
            await Limit(tenant, company, ct), Rights(actor));
    }

    private async Task<PurchaseFile> Append(ModuleActor actor, Guid company, Guid id, PurchaseEvent entry,
        PurchaseVersion? draft, CancellationToken ct)
    {
        db.Add(new PurchaseStep(actor.TenantId, company, id, entry.Sequence, entry.Revision, entry.Status,
            JsonSerializer.Serialize(new Change(entry, draft)), entry.Actor, entry.RecordedAt));
        await db.SaveChangesAsync(ct);
        return await Load(actor, company, id, ct);
    }

    public Task<PurchaseFile> Start(Guid tenant, Guid company, StartPurchase input, CancellationToken ct) =>
        Scope(tenant, company, "start", async actor =>
        {
            var ids = input.DemandIds;
            if (input.RequestId == Guid.Empty || ids is not { Length: >= 1 and <= 100 } ||
                ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Length) throw Invalid();
            var replay = await Rows<PurchaseOrder>(tenant, company).SingleOrDefaultAsync(o => o.RequestId == input.RequestId, ct);
            if (replay != null)
            {
                var file = await Load(actor, company, replay.Id, ct);
                var first = file.Versions[^1];
                if (first.OrderDate != input.OrderDate || first.Note != Note(input.Note) ||
                    !first.Lines.Select(l => l.Demand.Id).SequenceEqual(ids)) throw Conflict();
                return file;
            }
            var found = await Rows<PurchaseDemand>(tenant, company).Where(d => ids.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id, ct);
            if (found.Count != ids.Length) throw Missing();
            if (await Rows<PurchaseOrigin>(tenant, company).AnyAsync(o => ids.Contains(o.DemandId), ct)) throw Conflict();
            var demands = ids.Select(id => Decode<DemandLine>(found[id].Content)).ToArray();
            var supplier = await SupplierAt(tenant, demands[0].SupplierId, true, ct);
            var terms = await Terms(tenant, company, supplier.Id, input.OrderDate, ct);
            var draft = Compose(1, input.OrderDate, input.Note, supplier, terms, demands);
            var number = $"B-{input.OrderDate.Year}-{Guid.NewGuid():N}"[..19].ToUpperInvariant();
            var order = new PurchaseOrder(tenant, company, Guid.CreateVersion7(), input.RequestId, supplier.Id,
                number, actor.UserId, Now);
            db.Add(order);
            foreach (var id in ids)
                db.Add(new PurchaseOrigin(tenant, company, order.Id, id, actor.UserId, order.OccurredAt));
            var entry = new PurchaseEvent(1, 1, "draft", actor.UserId, order.OccurredAt, null, null, null);
            return await Append(actor, company, order.Id, entry, draft, ct);
        }, ct);

    public Task<PurchaseFile> Revise(Guid tenant, Guid company, Guid id, RevisePurchase input, CancellationToken ct) =>
        Scope(tenant, company, "revise", async actor =>
        {
            var file = await Load(actor, company, id, ct);
            var last = file.Events[0];
            var prior = file.Versions[0];
            if (last.Status is not ("draft" or "approved") || input.Sequence != last.Sequence) throw Conflict();
            var supplier = await SupplierAt(tenant, prior.Supplier.Id, true, ct);
            var terms = await Terms(tenant, company, supplier.Id, input.OrderDate, ct);
            var next = Compose(prior.Revision + 1, input.OrderDate, input.Note, supplier, terms,
                prior.Lines.Select(line => line.Demand).ToArray());
            if (prior.Supplier == supplier && prior.Agreement == terms && prior.OrderDate == next.OrderDate &&
                prior.Note == next.Note) throw Invalid();
            var entry = new PurchaseEvent(last.Sequence + 1, next.Revision, "draft", actor.UserId, Now,
                Text(input.Reason, 300), null, null);
            return await Append(actor, company, id, entry, next, ct);
        }, ct);

    private async Task EnsureCurrent(Guid tenant, Guid company, PurchaseVersion version, CancellationToken ct)
    {
        var supplier = await SupplierAt(tenant, version.Supplier.Id, true, ct);
        if (supplier != version.Supplier ||
            await Terms(tenant, company, supplier.Id, version.OrderDate, ct) != version.Agreement) throw Conflict();
    }

    public Task<PurchaseFile> Approve(Guid tenant, Guid company, Guid id, ApprovePurchase input, CancellationToken ct) =>
        Scope(tenant, company, "approve", async actor =>
        {
            var file = await Load(actor, company, id, ct);
            CheckApproval(file, input);
            await EnsureCurrent(tenant, company, file.Versions[0], ct);
            var entry = new PurchaseEvent(input.Sequence + 1, input.Revision, "approved", actor.UserId, Now,
                Text(input.Reason, 300), file.Rights.Unlimited ? null : file.Limit!.Amount, null);
            return await Append(actor, company, id, entry, null, ct);
        }, ct);

    public Task<PurchaseFile> Send(Guid tenant, Guid company, Guid id, SendPurchase input, CancellationToken ct) =>
        Dispatch(tenant, company, id, input, null, ct);

    public Task<PurchaseFile> Dispatch(Guid tenant, Guid company, Guid id, SendPurchase input, OrderFormat? format,
        CancellationToken ct) =>
        Scope(tenant, company, "send", async actor =>
        {
            var file = await Load(actor, company, id, ct);
            var message = mailbox.Prepare(file, input, Now, format);
            await EnsureCurrent(tenant, company, file.Versions[0], ct);
            db.Add(new PurchaseEnvelope(tenant, company, id, message.Reference, message.Revision,
                message.Recipient, message.Digest, message.Payload, actor.UserId, message.SentAt));
            var entry = new PurchaseEvent(input.Sequence + 1, input.Revision, input.TestLostReceipt ? "uncertain" : "sent",
                actor.UserId, message.SentAt, null, null, message.Reference, format?.Stamp);
            return await Append(actor, company, id, entry, null, ct);
        }, ct);

    public Task<PurchaseFile> Verify(Guid tenant, Guid company, Guid id, VerifyReceipt input, CancellationToken ct) =>
        Scope(tenant, company, "verify", async actor =>
        {
            var file = await Load(actor, company, id, ct);
            mailbox.Match(file, input.Sequence, input.Revision, file.Versions[0].Supplier.Id, input.Reference, "uncertain");
            var entry = new PurchaseEvent(input.Sequence + 1, input.Revision, "sent",
                actor.UserId, Now, null, null, input.Reference);
            return await Append(actor, company, id, entry, null, ct);
        }, ct);

    public Task<PurchaseFile> Reply(Guid tenant, Guid company, Guid id, PurchaseReply input, CancellationToken ct) =>
        RecordReply(tenant, company, id, input, null, ct);

    private async Task CheckReplySupplier(Guid tenant, PurchaseFile file, CancellationToken ct)
    {
        var supplier = file.Versions[0].Supplier;
        await db.LockSupplier(tenant, supplier.Id, ct);
        await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.reply_order', {file.Id.ToString()}, true)", ct);
        var latest = await db.Set<SupplierRevision>().AsNoTracking()
            .Where(s => s.TenantId == tenant && s.SupplierId == supplier.Id)
            .OrderByDescending(s => s.Revision).FirstOrDefaultAsync(ct);
        if (latest == null || !latest.Active || latest.Revision != supplier.Revision) throw Conflict();
    }

    public Task<PurchaseFile> InspectReply(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scope(tenant, company, "reply", async actor =>
        {
            var file = await Load(actor, company, id, ct);
            await CheckReplySupplier(tenant, file, ct);
            return file;
        }, ct);

    public Task<PurchaseFile> RecordReply(Guid tenant, Guid company, Guid id, PurchaseReply input, TradeReceipt? receipt,
        CancellationToken ct) =>
        Scope(tenant, company, "reply", async actor =>
        {
            var file = await Load(actor, company, id, ct);
            mailbox.Match(file, input.Sequence, input.Revision, input.SupplierId, input.Reference, "sent");
            var edi = file.Events[0].Edi;
            if (edi != null || receipt != null)
            {
                if (edi == null || receipt == null || receipt.Binding != edi.Binding ||
                    receipt.Profile != edi.Profile || receipt.Response == null || receipt.Order == null ||
                    receipt.State != (receipt.Order == input.Reference ? "processed" : "clarify")) throw Conflict();
                await CheckReplySupplier(tenant, file, ct);
                if (file.Events.Any(e => e.Edi?.Response == receipt.Response)) throw Conflict();
                if ((input.Decision == "sent") != (receipt.State == "clarify")) throw Invalid();
            }
            if (input.Decision is not ("confirmed" or "declined") &&
                !(input.Decision == "sent" && receipt?.State == "clarify")) throw Invalid();
            if (input.Decision == "declined" && await Rows<GoodsReceipt>(tenant, company).AnyAsync(r => r.OrderId == id, ct))
                throw Conflict();
            var entry = new PurchaseEvent(input.Sequence + 1, input.Revision, input.Decision, actor.UserId, Now,
                Text(input.Message, 500), null, input.Reference, receipt);
            return await Append(actor, company, id, entry, null, ct);
        }, ct);
}
