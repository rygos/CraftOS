using System.Text.Json;
using CraftOS.Api;
using CraftOS.Integrations;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Host;

internal sealed partial class TradeDesk
{
    public async Task<TradeRoute> EdiOptions(Guid tenant, Guid company, Guid order, CancellationToken ct)
    {
        var file = await orders.Read(tenant, company, order, ct);
        if (!file.Rights.TestSupplier || !file.Rights.TestEnabled) throw Forbidden();
        var profile = TradeAdapters.Edi;
        var channel = channels.Resolve(tenant, company, file.Versions[0].Supplier, profile);
        if (file.Events[0].Edi is { } sent && sent.Binding != channel?.Binding) channel = null;
        return new(profile.Id, profile.Standard, channel?.Release, channel is { Endpoint: null });
    }

    private async Task<(TradeChannel Channel, PurchaseFile Order)> Edi(Guid tenant, Guid company,
        Guid order, EdiQuery query, bool send, CancellationToken ct)
    {
        if (!query.Confirmed || query.Sequence < 1 || query.Revision < 1 || query.SupplierId == Guid.Empty ||
            (send ? query.Reference != null || query.Scenario != null :
                query.Reference == null || query.Scenario is not (null or "unknown" or "declined"))) throw Invalid();
        var file = send ? await orders.Read(tenant, company, order, ct)
            : await exchange.InspectReply(tenant, company, order, ct);
        if (!file.Rights.TestSupplier || !file.Rights.TestEnabled || send && !file.Rights.Send) throw Forbidden();
        var supplier = file.Versions[0].Supplier;
        var latest = file.Events[0];
        if (supplier.Id != query.SupplierId || file.Versions[0].Revision != query.Revision ||
            latest.Sequence != query.Sequence || latest.Status != (send ? "approved" : "sent") ||
            file.Transmission?.Reference != query.Reference) throw Conflict();
        var channel = channels.Resolve(tenant, company, supplier, TradeAdapters.Edi) ?? throw Unavailable();
        if (!send && (latest.Edi?.Binding != channel.Binding || file.Transmission == null)) throw Conflict();
        return (channel, file);
    }

    public async Task<PurchaseFile> Dispatch(Guid tenant, Guid company, Guid order, EdiQuery query, CancellationToken ct)
    {
        var (channel, _) = await Edi(tenant, company, order, query, true, ct);
        var stamp = new TradeReceipt(channel.Profile.Standard, channel.Binding, "sent", null, null);
        string Encode(PurchaseVersion version, string reference, DateTime now)
        {
            var lines = version.Lines.Select(x => new OrderItem(x.Demand.Article.SupplierItem, x.Demand.Quantity,
                x.Demand.Unit, x.Net, x.Demand.NeededBy)).ToArray();
            if (version.Currency != "EUR") throw Invalid();
            try { return Edifact.Order(channel.Account, channel.Partner, reference, version.OrderDate, now, lines); }
            catch (InvalidDataException) { throw Invalid(); }
        }
        var input = new SendPurchase(query.Sequence, query.Revision, query.SupplierId, query.Confirmed);
        return await exchange.Dispatch(tenant, company, order, input, new(stamp, Encode), ct);
    }

    public async Task<PurchaseFile> Answer(Guid tenant, Guid company, Guid order, EdiQuery query, CancellationToken ct)
    {
        var (channel, file) = await Edi(tenant, company, order, query, false, ct);
        var request = new TradeRequest(Guid.NewGuid(), TradeAdapters.Contract, channel.Release,
            channel.Profile.Standard, channel.Account, channel.Partner, null, null, null, null, file.Transmission!.Payload);
        OrderAnswer answer;
        try
        {
            var response = await channels.Exchange(channel, request, query.Scenario, ct);
            answer = Edifact.Answer(response);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw Unavailable(); }
        catch (HttpRequestException) { throw Unavailable(); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException) { throw Invalid(); }
        var (current, _) = await Edi(tenant, company, order, query, false, ct);
        if (channel != current) throw Conflict();
        var matched = answer.Order == file.Transmission.Reference;
        var receipt = new TradeReceipt(channel.Profile.Standard, channel.Binding,
            matched ? "processed" : "clarify", answer.Reference, answer.Order);
        var reason = !matched ? "ORDRSP zur Klärung · fremder Bestellbezug" :
            answer.Decision == "confirmed" ? "ORDRSP · bestätigt" : "ORDRSP · abgelehnt";
        var reply = new PurchaseReply(query.Sequence, query.Revision, query.SupplierId,
            query.Reference, matched ? answer.Decision : "sent", reason);
        return await exchange.RecordReply(tenant, company, order, reply, receipt, ct);
    }
}
