using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

public sealed partial class CustomerService
{
    public Task<AddressBookView> Addresses(Guid tenantId, Guid customerId, CancellationToken ct) =>
        AddressBook(tenantId, customerId, null, null, ct);

    public Task<AddressBookView> AddAddress(Guid tenantId, Guid customerId, long revision, AddressInput address, CancellationToken ct) =>
        AddressBook(tenantId, customerId, revision, scope =>
        {
            var row = AddressRules.Location(tenantId, customerId, Guid.CreateVersion7(), 1, address);
            db.Add(row);
            Audit(scope, row.Id, row.Revision, "address.created");
            return Task.FromResult("customer.address_added");
        }, ct);

    public Task<AddressBookView> UpdateAddress(Guid tenantId, Guid customerId, Guid addressId, long revision,
        AddressInput address, CancellationToken ct) =>
        AddressBook(tenantId, customerId, revision, async scope =>
        {
            var row = await Locations(tenantId, customerId).SingleOrDefaultAsync(a => a.Id == addressId, ct) ?? throw Missing();
            var next = AddressRules.Location(tenantId, customerId, addressId, row.Revision + 1, address);
            if (row.Kind != next.Kind) throw Invalid();
            db.Entry(row).CurrentValues.SetValues(next);
            Audit(scope, row.Id, next.Revision, "address.updated");
            return "customer.address_changed";
        }, ct);

    public Task<AddressBookView> SelectDestinations(Guid tenantId, Guid customerId, long revision,
        AddressChoice[]? addresses, PartyChoice[]? parties, CancellationToken ct) =>
        AddressBook(tenantId, customerId, revision, async _ =>
        {
            AddressRules.Validate(addresses, parties);
            var locations = addresses!.ToDictionary(a => AddressRules.Kind(a.Kind), a => a.AddressId);
            var assignments = parties!.ToDictionary(p => AddressRules.Role(p.Role), p => p.PartyId);
            var requested = locations.Values.ToArray();
            var found = await Locations(tenantId, customerId).Where(a => requested.Contains(a.Id))
                .Select(a => new { a.Kind, a.Id }).ToArrayAsync(ct);
            if (locations.Any(l => !found.Any(a => a.Kind == l.Key && a.Id == l.Value))) throw Missing();

            var targets = assignments.Values.Distinct().Order().ToArray();
            if (targets.Length > 0)
            {
                var active = await db.Set<Customer>().FromSql($"""
                    SELECT * FROM crm.customer WHERE tenant_id = {tenantId} AND id = ANY({targets})
                        AND NOT archived ORDER BY id FOR SHARE
                    """).AsNoTracking().ToArrayAsync(ct);
                if (active.Length != targets.Length) throw Missing();
            }

            var oldAddresses = await Choices(tenantId, customerId).ToArrayAsync(ct);
            foreach (var row in oldAddresses)
            {
                if (locations.Remove(row.Kind, out var addressId))
                    db.Entry(row).Property(a => a.AddressId).CurrentValue = addressId;
                else db.Remove(row);
            }
            foreach (var pair in locations) db.Add(new SelectedAddress(tenantId, customerId, pair.Key, pair.Value));

            var oldParties = await Parties(tenantId, customerId).ToArrayAsync(ct);
            foreach (var row in oldParties)
            {
                if (assignments.Remove(row.Role, out var partyId))
                    db.Entry(row).Property(p => p.PartyId).CurrentValue = partyId;
                else db.Remove(row);
            }
            foreach (var pair in assignments) db.Add(new CustomerParty(tenantId, customerId, pair.Key, pair.Value));
            return "customer.destinations_changed";
        }, ct);

    private IQueryable<CustomerAddress> Locations(Guid tenantId, Guid customerId) =>
        db.Set<CustomerAddress>().Where(a => a.TenantId == tenantId && a.CustomerId == customerId);
    private IQueryable<SelectedAddress> Choices(Guid tenantId, Guid customerId) =>
        db.Set<SelectedAddress>().Where(a => a.TenantId == tenantId && a.CustomerId == customerId);
    private IQueryable<CustomerParty> Parties(Guid tenantId, Guid customerId) =>
        db.Set<CustomerParty>().Where(p => p.TenantId == tenantId && p.CustomerId == customerId);

    private Task<AddressBookView> AddressBook(Guid tenantId, Guid customerId, long? revision,
        Func<CustomerScope, Task<string>>? edit, CancellationToken ct) =>
        InScope<AddressBookView>(tenantId, async scope =>
        {
            if (!scope.Rights.ReadAddresses || (edit is not null && !scope.Rights.EditAddresses)) throw Forbidden();
            var row = await Get(tenantId, customerId, ct);
            if (edit is not null && (row.Archived || revision != row.Revision)) throw Conflict();
            await db.Database.ExecuteSqlAsync($"""
                SELECT pg_catalog.set_config('craftos.crm_customer_id', {customerId.ToString()}, true),
                       pg_catalog.set_config('craftos.crm_addresses', {(edit is null ? "read" : "edit")}, true)
                """, ct);
            if (edit is not null)
            {
                var action = await edit(scope);
                var next = row.Revision + 1;
                db.Entry(row).Property(c => c.Revision).CurrentValue = next;
                Audit(scope, row.Id, next, action);
                await db.SaveChangesAsync(ct);
            }
            var selected = Choices(tenantId, customerId);
            var addresses = await Locations(tenantId, customerId).AsNoTracking().OrderBy(a => a.Kind).ThenBy(a => a.Id)
                .Select(a => new AddressView(a.Id, a.Kind, a.Street, a.PostalCode, a.City, a.Country, a.Revision,
                    selected.Any(s => s.Kind == a.Kind && s.AddressId == a.Id))).ToArrayAsync(ct);
            var parties = await (from party in Parties(tenantId, customerId)
                                 join target in Customers(tenantId) on party.PartyId equals target.Id
                                 orderby party.Role
                                 select new PartyView(party.Role, target.Id, target.Number, target.Name, target.Archived))
                .ToArrayAsync(ct);
            return new(customerId, row.Revision, scope.Rights.EditAddresses && !row.Archived, addresses, parties);
        }, ct);
}
