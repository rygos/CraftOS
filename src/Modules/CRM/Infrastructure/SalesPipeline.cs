using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

public sealed partial class CustomerService
{
    public Task<LeadView> Start(Guid tenantId, Guid customerId, OpenLead input, CancellationToken ct) =>
        SalesScope(tenantId, customerId, "pipeline", true, async scope =>
        {
            var lead = new Opportunity(tenantId, Guid.CreateVersion7(), customerId, scope.MembershipId,
                Name(input.Title), "new", null, SalesRules.Date(input.FollowUp), 1);
            db.Add(lead);
            await Record(scope, lead.Id, "opportunity.created", ct);
            return LeadDto(lead);
        }, ct);

    public Task<FollowUps> Upcoming(Guid tenantId, DateOnly through, CancellationToken ct) =>
        SalesScope(tenantId, null, "pipeline", false, async scope =>
        {
            SalesRules.Date(through);
            var due = from lead in Mine(scope)
                      join customer in Customers(tenantId) on lead.CustomerId equals customer.Id
                      where !customer.Archived && lead.FollowUp != null && lead.FollowUp <= through
                      select new { lead.Id, lead.CustomerId, customer.Name, lead.Title, lead.FollowUp };
            var total = await due.CountAsync(ct);
            var first = await due.OrderBy(l => l.FollowUp).ThenBy(l => l.Id).Take(5)
                .Select(l => new FollowUp(l.Id, l.CustomerId, l.Name, l.Title, l.FollowUp!.Value)).ToArrayAsync(ct);
            return new FollowUps(total, first);
        }, ct);

    public Task<LeadPage> Leads(Guid tenantId, Guid? customerId, DateOnly? dueBy, Guid? after, CancellationToken ct) =>
        SalesScope<LeadPage>(tenantId, customerId, "pipeline", false, async scope =>
        {
            var query = Mine(scope).AsNoTracking();
            if (customerId is Guid id) query = query.Where(o => o.CustomerId == id);
            if (dueBy is DateOnly date)
            {
                SalesRules.Date(date);
                var active = Customers(tenantId).Where(c => !c.Archived).Select(c => c.Id);
                query = query.Where(o => o.FollowUp != null && o.FollowUp <= date && active.Contains(o.CustomerId));
            }
            if (after is Guid cursor) query = query.Where(o => o.Id.CompareTo(cursor) > 0);
            var rows = await query.OrderBy(o => o.Id).Take(PageSize + 1).ToArrayAsync(ct);
            return new(rows.Take(PageSize).Select(LeadDto).ToArray(), rows.Length > PageSize ? rows[PageSize - 1].Id : null);
        }, ct);

    public Task<LeadView> Move(Guid tenantId, Guid customerId, Guid id, MoveLead input, CancellationToken ct) =>
        SalesScope(tenantId, customerId, "pipeline", true, async scope =>
        {
            var current = await Mine(scope).SingleOrDefaultAsync(o => o.CustomerId == customerId && o.Id == id, ct)
                ?? throw Missing();
            var next = SalesRules.Advance(current, input);
            db.Entry(current).CurrentValues.SetValues(next);
            await Record(scope, id, "opportunity.advanced", ct, next.Revision);
            return LeadDto(next);
        }, ct);

    private IQueryable<Opportunity> Mine(CustomerScope scope) =>
        db.Set<Opportunity>().Where(o => o.TenantId == scope.TenantId && o.OwnerMembershipId == scope.MembershipId);
    private static LeadView LeadDto(Opportunity row) =>
        new(row.Id, row.CustomerId, row.Title, row.Stage, row.Qualification, row.FollowUp, row.Revision);
}
