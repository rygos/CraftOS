using System.Globalization;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

public sealed partial class CustomerService
{
    public Task<GroupPage> Groups(Guid tenantId, Guid? after, CancellationToken ct) =>
        SalesScope<GroupPage>(tenantId, null, "prices", false, async _ =>
        {
            var query = PriceGroups(tenantId);
            if (after is Guid cursor) query = query.Where(g => g.Id.CompareTo(cursor) > 0);
            var rows = await query.OrderBy(g => g.Id).Take(PageSize + 1).ToArrayAsync(ct);
            return new(rows.Take(PageSize).Select(GroupDto).ToArray(), rows.Length > PageSize ? rows[PageSize - 1].Id : null);
        }, ct);

    public Task<GroupView> CreateGroup(Guid tenantId, NewGroup input, CancellationToken ct) =>
        SalesScope(tenantId, null, "prices", true, async scope =>
        {
            var row = new PriceGroup(tenantId, Guid.CreateVersion7(), Number(input.Code),
                Text(input.Label, 120) ?? throw Invalid());
            db.Add(row);
            await Record(scope, row.Id, "group.created", ct);
            return GroupDto(row);
        }, ct);

    public Task SetGroup(Guid tenantId, Guid customerId, SelectGroup input, CancellationToken ct) =>
        SalesScope(tenantId, customerId, "prices", true, async scope =>
        {
            if (input.GroupId is Guid id) await FindGroup(tenantId, id, ct);
            var row = new GroupSelection(tenantId, Guid.CreateVersion7(), customerId, input.GroupId, SalesRules.Date(input.Since));
            db.Add(row);
            await Record(scope, row.Id, "group.assigned", ct);
            return true;
        }, ct);

    public Task<RateView> CreateRate(Guid tenantId, Guid? customerId, Guid? groupId, NewRate input, CancellationToken ct) =>
        SalesScope(tenantId, customerId, "prices", true, async scope =>
        {
            var row = SalesRules.Rate(tenantId, customerId, groupId, input);
            if (groupId is Guid id) await FindGroup(tenantId, id, ct);
            // Both the predicate read and insert run serializably, including the first rate for a code.
            var existing = Rates(tenantId, row.Code, row.Currency).Where(r =>
                r.CustomerId == customerId && r.GroupId == groupId && (r.Until == null || r.Until > row.Since));
            if (row.Until is DateOnly until) existing = existing.Where(r => r.Since < until);
            if (await existing.AnyAsync(ct)) throw Conflict();
            db.Add(row);
            await Record(scope, row.Id, "rate.created", ct);
            return RateDto(row);
        }, ct);

    public Task<TermsAt> Terms(Guid tenantId, Guid customerId, string code, string currency, DateOnly date, CancellationToken ct) =>
        SalesScope<TermsAt>(tenantId, customerId, "prices", false, async _ =>
        {
            SalesRules.Date(date);
            var selection = await db.Set<GroupSelection>().AsNoTracking()
                .Where(g => g.TenantId == tenantId && g.CustomerId == customerId && g.Since <= date)
                .OrderByDescending(g => g.Since).FirstOrDefaultAsync(ct);
            var applicable = Rates(tenantId, Number(code), SalesRules.Currency(currency))
                .Where(r => r.Since <= date && (r.Until == null || r.Until > date));
            GroupView? group = null;
            CustomerRate? shared = null;
            if (selection?.GroupId is Guid id)
            {
                group = GroupDto(await FindGroup(tenantId, id, ct));
                shared = await applicable.SingleOrDefaultAsync(r => r.GroupId == id, ct);
            }
            var own = await applicable.SingleOrDefaultAsync(r => r.CustomerId == customerId, ct);
            return new(date, group, shared is null ? null : RateDto(shared), own is null ? null : RateDto(own),
                own is not null ? "customer" : shared is not null ? "group" : null);
        }, ct);

    private IQueryable<PriceGroup> PriceGroups(Guid tenantId) =>
        db.Set<PriceGroup>().AsNoTracking().Where(g => g.TenantId == tenantId);
    private async Task<PriceGroup> FindGroup(Guid tenantId, Guid id, CancellationToken ct) =>
        await PriceGroups(tenantId).SingleOrDefaultAsync(g => g.Id == id, ct) ?? throw Missing();
    private IQueryable<CustomerRate> Rates(Guid tenantId, string code, string currency) =>
        db.Set<CustomerRate>().AsNoTracking().Where(r => r.TenantId == tenantId && r.Code == code && r.Currency == currency);
    private static GroupView GroupDto(PriceGroup row) => new(row.Id, row.Code, row.Label);
    private static RateView RateDto(CustomerRate row) =>
        new(row.Id, row.Code, row.Currency, row.Amount.ToString("0.0000", CultureInfo.InvariantCulture),
            row.DiscountBps, row.Since, row.Until);
}
