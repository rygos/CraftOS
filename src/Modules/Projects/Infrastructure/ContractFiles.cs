using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

public sealed partial class OrderRegister : IOrderContracts
{
    private DateTime ContractNow()
    {
        var instant = clock.GetUtcNow().UtcDateTime;
        return instant.AddTicks(-(instant.Ticks % 10)); // Match the precision of PostgreSQL timestamps on a replay.
    }

    private Task<T> InContract<T>(Guid tenant, Guid customer, Guid orderId, string command, OrderEntry? recipientOrder,
        ReleaseChange? send, Func<CustomerScope, OrderEntry, ContractAccess, Task<T>> action, CancellationToken ct) =>
        customers.WithCustomer(tenant, customer, command is not ("read" or "read_deed"), scope =>
        {
            var a = scope.Rights.Activity;
            if (!a.ReadContracts || !a.ReadOrders) throw Denied();
            var access = new ContractAccess(a.EditContracts, a.SendContracts, a.ReadSecurities, a.ManageSecurities,
                a.ReadDeeds, a.ReleaseSecurities, a.PaySecurities);
            ContractRules.Authorize(access, command);
            Task<T> Execute() => Transaction(scope, "read", async () =>
            {
                var ids = scope.Companies.Select(c => c.Id).ToArray();
                var row = await db.Set<RegisteredOrder>().AsNoTracking().SingleOrDefaultAsync(o => o.TenantId == tenant &&
                    o.CustomerId == customer && o.Id == orderId && ids.Contains(o.CompanyId), ct) ?? throw Unknown();
                var linked = await Origins(tenant, customer).AnyAsync(o => o.OrderId == orderId, ct);
                if (linked && !a.ReadOrderBasis) throw Denied();
                if (recipientOrder != null && recipientOrder.CompanyId != row.CompanyId) throw Stale();
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.contract_access', 'staff', true),
                           set_config('craftos.contract_order', {orderId.ToString()}, true),
                           set_config('craftos.contract_command', {command}, true),
                           set_config('craftos.contract_deed', {(a.ReadDeeds ? "allow" : "deny")}, true)
                    """, ct);
                return await action(scope, View(row) with { FromQuote = linked }, access);
            }, ct);
            if (send == null) return Execute();
            if (recipientOrder == null || !scope.Companies.Any(c => c.Id == recipientOrder.CompanyId)) throw Unknown();
            var target = new ContractParty(tenant, customer, recipientOrder.CompanyId, orderId, send.GrantId, send.UserId);
            return contractGrants.ForRecipient(target, scope.ActorId, Execute, ct);
        }, ct);

    private IQueryable<ContractEntry> ContractRows(Guid tenant, Guid customer, Guid company, Guid order) =>
        db.Set<ContractEntry>().AsNoTracking().Where(r => r.TenantId == tenant && r.CustomerId == customer &&
            r.CompanyId == company && r.OrderId == order).OrderBy(r => r.Revision);

    private async Task<ContractHistory> HistoryOf(Guid tenant, OrderEntry order, CancellationToken ct)
    {
        var file = new ContractHistory();
        var rows = ContractRows(tenant, order.CustomerId, order.CompanyId, order.Id);
        await foreach (var row in rows.AsAsyncEnumerable().WithCancellation(ct)) file.Apply(row);
        return file;
    }

    public Task<ContractFile> Contract(Guid tenantId, Guid customerId, Guid orderId, CancellationToken ct) =>
        InContract(tenantId, customerId, orderId, "read", null, null, async (_, order, access) =>
            (await HistoryOf(tenantId, order, ct)).View(order, access, DateOnly.FromDateTime(ContractNow())), ct);

    public Task<GuaranteeDeed> Deed(Guid tenantId, Guid customerId, Guid orderId, Guid guaranteeId, CancellationToken ct) =>
        InContract(tenantId, customerId, orderId, "read_deed", null, null, async (_, order, _) =>
        {
            var row = await db.Set<OrderDeed>().AsNoTracking().SingleOrDefaultAsync(d => d.TenantId == tenantId &&
                d.CompanyId == order.CompanyId && d.CustomerId == customerId && d.OrderId == orderId &&
                d.GuaranteeId == guaranteeId, ct) ?? throw Unknown();
            if (Fingerprint(row.Content) != row.Digest) throw ContractRules.Corrupt();
            var copy = JsonSerializer.Deserialize<GuaranteeDeed>(row.Content);
            if (copy == null || copy.GuaranteeId != guaranteeId || copy.RecordedBy != row.ActorId)
                throw ContractRules.Corrupt();
            return copy with { Digest = row.Digest };
        }, ct);

    public async Task<ContractFile> Change(Guid tenantId, Guid customerId, Guid orderId, ContractAction input,
        CancellationToken ct)
    {
        var command = ContractRules.Operation(input);
        OrderEntry? entry = null;
        OrderTerms? terms = null;
        if (input.Base != null || input.Send != null)
        {
            entry = await Read(tenantId, customerId, orderId, ct);
            if (input.Base != null && entry.FromQuote)
                terms = (await Basis(tenantId, customerId, orderId, ct)).Terms;
        }
        return await InContract(tenantId, customerId, orderId, command, entry, input.Send, async (scope, order, access) =>
        {
            var book = await HistoryOf(tenantId, order, ct);
            if (input.Revision != book.Revision) throw Stale();
            var now = ContractNow();
            var id = Guid.CreateVersion7();
            var actor = scope.ActorId;
            var company = scope.Companies.Single(c => c.Id == order.CompanyId);
            var change = PlanContract(input, book, order, terms, company.Name, access, actor, id, now);
            var row = new ContractEntry(tenantId, orderId, order.CompanyId, customerId, book.Revision + 1,
                id, command, actor, now, input.Send?.GrantId ?? (input.Withdraw != null ? book.Open?.GrantId : null),
                input.Send?.UserId ?? (input.Withdraw != null ? book.Open?.RecipientId : null), JsonSerializer.Serialize(change));
            book.Apply(row);
            db.Add(row);
            if (input.Guarantee != null)
                db.Add(Certificate(row, (ContractGuarantee)change, input.Guarantee, book.Current!.Work.Currency));
            await db.SaveChangesAsync(ct);
            return book.View(order, access, DateOnly.FromDateTime(now));
        }, ct);
    }
}
