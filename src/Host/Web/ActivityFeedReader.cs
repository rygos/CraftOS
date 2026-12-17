using CraftOS.Api;
using CraftOS.Communication.Contracts.V1;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Host;

internal sealed class ActivityFeedReader(ICustomerHistory history, IOrderRegister orders, IMessageStore messages) : IActivityFeed
{
    public async Task<ActivityFeed> Read(Guid tenantId, Guid customerId, DateTime? before, Guid? beforeId, long? beforeRevision,
        CancellationToken ct)
    {
        var customer = await history.Changes(tenantId, customerId, before, beforeId, beforeRevision, ct);
        var entries = customer.Events.ToList();
        var total = customer.Total;
        if (customer.Rights.ReadOrders)
        {
            var results = await orders.History(tenantId, customerId, before, beforeId, ct);
            entries.AddRange(results.Items.Select(o =>
                new ActivityEntry(o.OccurredAt, o.Id, 1, "order", $"{o.Number} · {o.Title}", o.CompanyId)));
            total += results.Total;
        }
        if (customer.Rights.ReadMessages)
        {
            var results = await messages.History(tenantId, customerId, before, beforeId, ct);
            entries.AddRange(results.Items.Select(m =>
                new ActivityEntry(m.OccurredAt, m.Id, 1, "message", m.Subject, m.CompanyId)));
            total += results.Total;
        }
        var page = entries.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).ThenByDescending(e => e.Revision)
            .Take(25).ToArray();
        var next = entries.Count > page.Length ? new ActivityCursor(page[^1].At, page[^1].Id, page[^1].Revision) : null;
        return new(customer.Companies, page, total, next);
    }
}
