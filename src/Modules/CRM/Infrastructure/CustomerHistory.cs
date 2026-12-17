using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.CRM;

public sealed partial class CustomerService : ICustomerHistory
{
    public Task<T> WithDirectory<T>(Guid tenantId,
        Func<CustomerScope, Func<Guid[], Task<CustomerSummary[]>>, Task<T>> action, CancellationToken ct) =>
        InScope(tenantId, scope => action(scope, ids =>
        {
            if (ids.Length > 25) throw CustomerRules.Invalid();
            return Customers(tenantId).AsNoTracking().Where(c => ids.Contains(c.Id))
                .Select(c => new CustomerSummary(c.Id, c.Number, c.Kind, c.Name, c.Revision, c.Archived))
                .ToArrayAsync(ct);
        }), ct);

    public Task<T> WithCustomer<T>(Guid tenantId, Guid customerId, bool requireActive,
        Func<CustomerScope, Task<T>> action, CancellationToken ct) =>
        InScope(tenantId, async scope =>
        {
            if (requireActive)
            {
                await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.crm_link', {customerId.ToString()}, true)", ct);
                await ActiveParty(tenantId, customerId, ct);
            }
            else await Get(tenantId, customerId, ct);
            return await action(scope);
        }, ct);

    private sealed record ChangeRecord(Guid SubjectId, long Revision, string Action, DateTime OccurredAt);

    public Task<CustomerActivity> Changes(Guid tenantId, Guid customerId, DateTime? before, Guid? beforeId,
        long? beforeRevision, CancellationToken ct) =>
        WithCustomer<CustomerActivity>(tenantId, customerId, false, async scope =>
        {
            var rights = scope.Rights.Activity;
            if (!rights.ReadHistory) throw Forbidden();
            if ((before is null) != (beforeId is null) || (before is null) != (beforeRevision is null) ||
                before is { Kind: not DateTimeKind.Utc } || beforeId == Guid.Empty || beforeRevision is < 1)
                throw CustomerRules.Invalid();
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.crm_history', {customerId.ToString()}, true),
                       set_config('craftos.crm_addresses', {(scope.Rights.ReadAddresses ? "read" : "none")}, true)
                """, ct);
            var events = db.Database.SqlQuery<ChangeRecord>($"""
                SELECT subject_id AS "SubjectId", revision AS "Revision", action AS "Action", occurred_at AS "OccurredAt"
                FROM crm.customer_timeline WHERE tenant_id = {tenantId} AND subject_id = {customerId}
                """);
            var total = await events.LongCountAsync(ct);
            if (before is DateTime time && beforeId is Guid cursor && beforeRevision is long version)
                events = events.Where(r => r.OccurredAt < time || (r.OccurredAt == time &&
                    (r.SubjectId.CompareTo(cursor) < 0 || (r.SubjectId == cursor && r.Revision < version))));
            var ledger = (await events.OrderByDescending(c => c.OccurredAt).ThenByDescending(c => c.Revision)
                .Take(26).ToArrayAsync(ct)).Select(c =>
                    new ActivityEntry(c.OccurredAt, c.SubjectId, c.Revision, "customer", c.Action, null)).ToList();
            if (rights.ReadNotes)
            {
                await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.crm_activity', {"notes.read"}, true)", ct);
                var notes = Notes(scope, customerId);
                total += await notes.LongCountAsync(ct);
                if (before is DateTime at && beforeId is Guid id)
                    notes = notes.Where(n => n.OccurredAt < at || (n.OccurredAt == at && n.Id.CompareTo(id) < 0));
                var page = await notes.OrderByDescending(n => n.OccurredAt).ThenByDescending(n => n.Id)
                    .Take(26).ToArrayAsync(ct);
                ledger.AddRange(page.Select(n =>
                    new ActivityEntry(n.OccurredAt, n.Id, 1, "note", n.Private ? "private" : "team", null)));
            }
            return new(rights, rights.ReadOrders || rights.ReadMessages ? scope.Companies : [], ledger.ToArray(), total);
        }, ct);

    private IQueryable<ConversationNote> Notes(CustomerScope scope, Guid customerId) =>
        db.Set<ConversationNote>().AsNoTracking().Where(n => n.TenantId == scope.TenantId &&
            n.CustomerId == customerId && (!n.Private || n.ActorId == scope.ActorId));
}
