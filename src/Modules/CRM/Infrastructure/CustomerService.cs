using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

public sealed partial class CustomerService(CrmDbContext db, ICustomerAccess access, ICreditAdapter credit) : ICustomers, ICustomerLink
{
    private const int PageSize = 25;

    public Task<CustomerCount[]> Counts(Guid tenantId, CancellationToken ct) =>
        InScope(tenantId, _ => Customers(tenantId).Where(c => !c.Archived).GroupBy(c => c.Kind)
            .OrderBy(g => g.Key).Select(g => new CustomerCount(g.Key, g.Count())).ToArrayAsync(ct), ct);

    public Task<CustomerPage> Search(Guid tenantId, string? term, string? kind, bool archived, Guid? after, CancellationToken ct) =>
        InScope<CustomerPage>(tenantId, async scope =>
        {
            var query = Customers(tenantId).AsNoTracking().Where(c => c.Archived == archived);
            if (kind is not null)
            {
                var filter = Kind(kind);
                query = query.Where(c => c.Kind == filter);
            }
            if (after is Guid cursor) query = query.Where(c => c.Id.CompareTo(cursor) > 0);
            if (Text(term, 160)?.ToLowerInvariant() is string text)
                query = query.Where(c => c.Number.ToLower().Contains(text) || c.Name.ToLower().Contains(text));
            var rows = await query.OrderBy(c => c.Id).Take(PageSize + 1)
                .Select(c => new CustomerSummary(c.Id, c.Number, c.Kind, c.Name, c.Revision, c.Archived)).ToArrayAsync(ct);
            return new(rows.Take(PageSize).ToArray(), rows.Length > PageSize ? rows[PageSize - 1].Id : null, scope.Rights);
        }, ct);

    public Task<CustomerDetail> Read(Guid tenantId, Guid id, CancellationToken ct) =>
        InScope(tenantId, async scope => await Detail(scope, await Get(tenantId, id, ct), ct), ct);

    public Task<CustomerDetail> Create(Guid tenantId, Guid requestId, CustomerInput input, CancellationToken ct) =>
        InScope(tenantId, async scope =>
        {
            Authorize(scope, input);
            if (requestId == Guid.Empty) throw Invalid();
            await NumberLock(tenantId, CustomerSeries, ct);
            var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
            var prior = await Customers(tenantId).SingleOrDefaultAsync(c => c.CreatorId == scope.ActorId
                && c.RequestId == requestId, ct);
            if (prior is not null)
            {
                if (prior.RequestDigest != digest) throw Conflict();
                return await Detail(scope, prior, ct);
            }
            var choice = await ChooseNumber(scope, CustomerSeries, input.Number, await CurrentNumberSeries(tenantId, CustomerSeries, ct), ct);
            var row = new Customer(tenantId, Guid.CreateVersion7(), choice.Number, Kind(input.Kind),
                Name(input.Name), 1, false, scope.ActorId, requestId, digest);
            db.Add(row);
            ClaimCustomer(scope, row.Id, choice);
            if (input.Contacts is not null) await Link(scope, row.Id, input.Contacts, ct);
            return await Save(scope, row, "customer.created", ct);
        }, ct, IsolationLevel.ReadCommitted);

    public Task<CustomerDetail> Update(Guid tenantId, Guid id, long revision, CustomerInput input, CancellationToken ct) =>
        InScope(tenantId, async scope =>
        {
            Authorize(scope, input);
            await NumberLock(tenantId, CustomerSeries, ct);
            var row = await Get(tenantId, id, ct);
            if (row.Archived || row.Revision != revision) throw Conflict();
            var number = Number(input.Number);
            NumberChoice? amendment = null;
            if (number != row.Number)
            {
                var state = await CurrentNumberSeries(tenantId, CustomerSeries, ct);
                if (state?.Edition.Mode == Automatic || await IsAutomaticCustomer(tenantId, id, ct)) throw Conflict();
                amendment = await ChooseNumber(scope, CustomerSeries, number, state, ct);
            }
            var next = row with
            {
                Number = number, Kind = Kind(input.Kind), Name = Name(input.Name), Revision = revision + 1
            };
            db.Entry(row).CurrentValues.SetValues(next);
            if (input.Contacts is not null) await Link(scope, id, input.Contacts, ct);
            if (amendment is not null)
            {
                // The DB rejects every previously claimed target, including this customer's own aliases.
                // The reverse root-to-claim FK is deferred, so save the changed root before adding
                // its new claim. Both saves are in this same transaction; an error rolls both back.
                await db.SaveChangesAsync(ct);
                ClaimCustomer(scope, id, amendment);
            }
            return await Save(scope, next, "customer.updated", ct);
        }, ct, IsolationLevel.ReadCommitted);

    public Task<CustomerDetail> SetArchived(Guid tenantId, Guid id, long revision, bool archived, CancellationToken ct) =>
        InScope(tenantId, async scope =>
        {
            if (!scope.Rights.EditCustomers) throw Forbidden();
            var row = await Get(tenantId, id, ct);
            if (row.Revision != revision || row.Archived == archived) throw Conflict();
            if (!archived && await Merges(tenantId).AnyAsync(m => m.SourceId == id, ct)) throw Conflict();
            var next = row with { Archived = archived, Revision = revision + 1 };
            db.Entry(row).CurrentValues.SetValues(next);
            return await Save(scope, next, archived ? "customer.archived" : "customer.restored", ct);
        }, ct);

    public Task<ContactPage> FindContacts(Guid tenantId, string? term, Guid? after, CancellationToken ct) =>
        InScope<ContactPage>(tenantId, async scope =>
        {
            if (!scope.Rights.ReadContacts) throw Forbidden();
            var query = People(tenantId).AsNoTracking();
            if (after is Guid cursor) query = query.Where(p => p.Id.CompareTo(cursor) > 0);
            if (Text(term, 160)?.ToLowerInvariant() is string text)
                query = query.Where(p => p.Name.ToLower().Contains(text) ||
                    (p.Email != null && p.Email.ToLower().Contains(text)) || (p.Phone != null && p.Phone.Contains(text)));
            var rows = await query.OrderBy(p => p.Id).Take(PageSize + 1).ToArrayAsync(ct);
            return new(rows.Take(PageSize).Select(View).ToArray(), rows.Length > PageSize ? rows[PageSize - 1].Id : null);
        }, ct);

    public Task<ContactView> UpdateContact(Guid tenantId, Guid contactId, long revision, string? name,
        string? email, string? phone, CancellationToken ct) =>
        InScope(tenantId, async scope =>
        {
            if (!scope.Rights.EditContacts) throw Forbidden();
            var row = await People(tenantId).SingleOrDefaultAsync(p => p.Id == contactId, ct) ?? throw Missing();
            if (row.Revision != revision) throw Conflict();
            var next = Person(tenantId, contactId, revision + 1, name, email, phone);
            db.Entry(row).CurrentValues.SetValues(next);
            Audit(scope, contactId, next.Revision, "contact.updated");
            await db.SaveChangesAsync(ct);
            return View(next);
        }, ct);

    private IQueryable<Customer> Customers(Guid tenantId) => db.Set<Customer>().Where(c => c.TenantId == tenantId);
    private IQueryable<Contact> People(Guid tenantId) => db.Set<Contact>().Where(p => p.TenantId == tenantId);
    private IQueryable<ContactLink> Links(Guid tenantId, Guid id) =>
        db.Set<ContactLink>().Where(l => l.TenantId == tenantId && l.CustomerId == id);

    private async Task<Customer> Get(Guid tenantId, Guid id, CancellationToken ct) =>
        await Customers(tenantId).SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw Missing();

    private static void Authorize(CustomerScope scope, CustomerInput input)
    {
        if (!scope.Rights.EditCustomers) throw Forbidden();
        if (input is null) throw Invalid();
        if (input.Contacts is not null && !scope.Rights.EditContacts) throw Forbidden();
    }

    private async Task Link(CustomerScope scope, Guid customerId, ContactInput[] inputs, CancellationToken ct)
    {
        var tenantId = scope.TenantId;
        var ids = References(inputs);
        if (ids.Length > 0 && await People(tenantId).CountAsync(p => ids.Contains(p.Id), ct) != ids.Length) throw Missing();
        var current = await Links(tenantId, customerId).ToArrayAsync(ct);
        db.RemoveRange(current.Where(l => !ids.Contains(l.ContactId)));
        foreach (var id in ids.Except(current.Select(l => l.ContactId))) db.Add(new ContactLink(tenantId, customerId, id));
        foreach (var input in inputs.Where(p => p.Id is null))
        {
            var person = Person(tenantId, Guid.CreateVersion7(), 1, input.Name, input.Email, input.Phone);
            db.Add(person);
            db.Add(new ContactLink(tenantId, customerId, person.Id));
            Audit(scope, person.Id, 1, "contact.created");
        }
    }

    private static ContactView View(Contact p) => new(p.Id, p.Name, p.Email, p.Phone, p.Revision);

    private async Task<CustomerDetail> Detail(CustomerScope scope, Customer row, CancellationToken ct)
    {
        ContactView[]? people = null;
        if (scope.Rights.ReadContacts)
        {
            var ids = Links(scope.TenantId, row.Id).Select(l => l.ContactId);
            var rows = await People(scope.TenantId).AsNoTracking().Where(p => ids.Contains(p.Id))
                .OrderBy(p => p.Name).ThenBy(p => p.Id).ToArrayAsync(ct);
            people = rows.Select(View).ToArray();
        }
        var target = row.Archived ? await Successor(scope.TenantId, row.Id, ct) : null;
        return new(new(row.Id, row.Number, row.Kind, row.Name, row.Revision, row.Archived), scope.Rights, people,
            target is null ? null : new(target.Id, target.Number, target.Kind, target.Name, target.Revision, target.Archived),
            scope.Creator && scope.Rights.EditCustomers && scope.Rights.EditContacts,
            await IsAutomaticCustomer(scope.TenantId, row.Id, ct));
    }

    private void Audit(CustomerScope scope, Guid id, long revision, string action) =>
        db.Add(new CustomerChange(scope.TenantId, id, revision, scope.ActorId, action, DateTime.UtcNow));

    private async Task<CustomerDetail> Save(CustomerScope scope, Customer next, string action, CancellationToken ct)
    {
        Audit(scope, next.Id, next.Revision, action);
        await db.SaveChangesAsync(ct);
        return await Detail(scope, next, ct);
    }

    private Task<T> InScope<T>(Guid tenantId, Func<CustomerScope, Task<T>> action, CancellationToken ct,
        IsolationLevel isolation = IsolationLevel.RepeatableRead) =>
        access.WithAccess(tenantId, async scope =>
        {
            if (tenantId == Guid.Empty || scope.TenantId != tenantId || scope.ActorId == Guid.Empty ||
                scope.MembershipId == Guid.Empty || (scope.Rights.EditContacts && !scope.Rights.ReadContacts) ||
                (scope.Rights.EditAddresses && (!scope.Rights.ReadAddresses || !scope.Rights.EditCustomers))) throw Forbidden();
            await using var tx = await db.Database.BeginTransactionAsync(isolation, ct);
            try
            {
                var contacts = scope.Rights.EditContacts ? "edit" : scope.Rights.ReadContacts ? "read" : "none";
                await db.Database.ExecuteSqlAsync($"""
                    SELECT pg_catalog.set_config('craftos.tenant_id', {tenantId.ToString()}, true),
                           pg_catalog.set_config('craftos.actor_id', {scope.ActorId.ToString()}, true),
                           pg_catalog.set_config('craftos.membership_id', {scope.MembershipId.ToString()}, true),
                           pg_catalog.set_config('craftos.crm_customers', {(scope.Rights.EditCustomers ? "edit" : "read")}, true),
                           pg_catalog.set_config('craftos.crm_contacts', {contacts}, true)
                    """, ct);
                var result = await action(scope);
                await tx.CommitAsync(ct);
                return result;
            }
            catch (Exception e) when (e is DbUpdateConcurrencyException ||
                e.GetBaseException() is PostgresException { SqlState: "23505" or "40001" or "40P01" or "55P03" })
            {
                throw Conflict();
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }, ct);

    private static CustomerException Forbidden() => new(CustomerError.Forbidden);
    private static CustomerException Conflict() => new(CustomerError.Conflict);
    private static CustomerException Missing() => new(CustomerError.NotFound);
}
