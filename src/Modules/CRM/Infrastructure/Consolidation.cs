using System.Data;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

public sealed partial class CustomerService : ICustomerConsolidation
{
    private IQueryable<CustomerMerge> Merges(Guid tenantId) =>
        db.Set<CustomerMerge>().Where(m => m.TenantId == tenantId);

    private async Task AllowConsolidation(CustomerScope scope, CancellationToken ct)
    {
        if (!scope.Creator || !scope.Rights.EditCustomers || !scope.Rights.EditContacts) throw Forbidden();
        await db.Database.ExecuteSqlRawAsync("SELECT set_config('craftos.consolidate', 'owner', true)", ct);
    }

    private IQueryable<Customer> Suggestions(Customer target)
    {
        var tenant = target.TenantId;
        var contacts = Links(tenant, target.Id).Select(x => x.ContactId);
        var shared = db.Set<ContactLink>().Where(l => l.TenantId == tenant && contacts.Contains(l.ContactId))
            .Select(l => l.CustomerId);
        var originals = Merges(tenant).Select(m => m.TargetId);
        return from c in Customers(tenant)
               join basis in Customers(tenant) on c.Kind equals basis.Kind
               where basis.Id == target.Id && c.Id != target.Id && !c.Archived && !originals.Contains(c.Id)
                  && (c.Name.ToLower() == basis.Name.ToLower() || shared.Contains(c.Id))
               select c;
    }

    private static async Task<CustomerMatches> Matches(IQueryable<Customer> query, Guid? after, CancellationToken ct)
    {
        if (after is Guid cursor) query = query.Where(c => c.Id.CompareTo(cursor) > 0);
        var rows = await query.OrderBy(c => c.Id).Take(PageSize + 1)
            .Select(c => new CustomerSummary(c.Id, c.Number, c.Kind, c.Name, c.Revision, c.Archived)).ToArrayAsync(ct);
        return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize ? rows[PageSize - 1].Id : null);
    }

    public Task<CustomerMatches> Candidates(Guid tenantId, Guid targetId, Guid? after, CancellationToken ct) =>
        InScope(tenantId, async scope =>
        {
            await AllowConsolidation(scope, ct);
            var target = await Get(tenantId, targetId, ct);
            if (target.Archived) throw Conflict();
            return await Matches(Suggestions(target), after, ct);
        }, ct);

    public Task<CustomerMatches> Sources(Guid tenantId, Guid targetId, Guid? after, CancellationToken ct) =>
        InScope(tenantId, async _ =>
        {
            await Get(tenantId, targetId, ct);
            var sources = Merges(tenantId).Where(m => m.TargetId == targetId).Select(m => m.SourceId);
            return await Matches(Customers(tenantId).Where(c => sources.Contains(c.Id)), after, ct);
        }, ct);

    private async Task<Customer?> Successor(Guid tenantId, Guid sourceId, CancellationToken ct)
    {
        var target = await Merges(tenantId).Where(m => m.SourceId == sourceId)
            .Select(m => (Guid?)m.TargetId).SingleOrDefaultAsync(ct);
        return target is Guid id ? await Get(tenantId, id, ct) : null;
    }

    public Task<CustomerDetail> Merge(Guid tenantId, Guid targetId, ConfirmMerge request, CancellationToken ct) =>
        InScope(tenantId, async scope =>
        {
            await AllowConsolidation(scope, ct);
            if (!request.Confirmed || request.SourceId == targetId || request.SourceId == Guid.Empty ||
                string.IsNullOrEmpty(request.SourceNumber)) throw Invalid();
            var target = await Get(tenantId, targetId, ct);
            var source = await Get(tenantId, request.SourceId, ct);
            if (target.Archived || source.Archived || source.Number != request.SourceNumber ||
                source.Revision != request.SourceRevision || target.Revision != request.TargetRevision ||
                !await Suggestions(target).AnyAsync(c => c.Id == source.Id, ct)) throw Conflict();

            var current = await Links(tenantId, targetId).Select(l => l.ContactId).ToArrayAsync(ct);
            var prior = await Links(tenantId, source.Id).Select(l => l.ContactId).ToArrayAsync(ct);
            if (current.Union(prior).Count() > 32) throw Conflict();
            foreach (var id in prior.Except(current)) db.Add(new ContactLink(tenantId, targetId, id));

            db.Add(new CustomerMerge(tenantId, source.Id, target.Id, source.Revision, target.Revision,
                scope.ActorId, DateTime.UtcNow));
            db.Entry(source).CurrentValues.SetValues(source with { Archived = true, Revision = source.Revision + 1 });
            var next = target with { Revision = target.Revision + 1 };
            db.Entry(target).CurrentValues.SetValues(next);
            Audit(scope, source.Id, request.SourceRevision + 1, "customer.archived");
            return await Save(scope, next, "customer.updated", ct);
        }, ct, IsolationLevel.Serializable);
}
