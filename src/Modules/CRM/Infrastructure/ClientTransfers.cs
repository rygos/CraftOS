using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

public sealed partial class CustomerService : ICustomerTransfers
{
    private const int TransferLimit = 200;

    public Task<ClientExport> ExportClients(Guid tenantId, Guid? after, CancellationToken ct) =>
        InScope<ClientExport>(tenantId, async scope =>
        {
            await AllowConsolidation(scope, ct);
            var query = Customers(tenantId).AsNoTracking().Where(c => !c.Archived);
            if (after is Guid cursor) query = query.Where(c => c.Id.CompareTo(cursor) > 0);
            var clients = await query.OrderBy(c => c.Id).Take(TransferLimit + 1).ToArrayAsync(ct);
            var ids = clients.Select(c => c.Id).ToArray();
            var links = await (from link in db.Set<ContactLink>()
                               join contact in People(tenantId) on link.ContactId equals contact.Id
                               where link.TenantId == tenantId && ids.Contains(link.CustomerId)
                               orderby contact.Id
                               select new { link.CustomerId, Contact = contact }).AsNoTracking().ToArrayAsync(ct);
            var byClient = links.ToLookup(l => l.CustomerId, l => l.Contact);
            var rows = new List<ClientRecord>();
            Guid? last = null;
            foreach (var client in clients)
            {
                var people = byClient[client.Id].ToArray();
                if (rows.Count + Math.Max(1, people.Length) > TransferLimit)
                    return new(rows.ToArray(), last ?? throw Conflict());
                foreach (var person in people.DefaultIfEmpty())
                {
                    rows.Add(new(rows.Count + 2, client.Id.ToString(), client.Number, client.Kind, client.Name,
                        person?.Id.ToString() ?? "", person?.Name ?? "", person?.Email ?? "", person?.Phone ?? ""));
                }
                last = client.Id;
            }
            return new(rows.ToArray(), null);
        }, ct);

    private sealed record ClientKey(string Reference, string Number, string Kind, string Name);

    private sealed class ClientBatch
    {
        public readonly Dictionary<string, ClientKey> Clients = [];
        public readonly Dictionary<string, Contact> People = [];
        public readonly Dictionary<string, HashSet<string>> Links = [];
        public readonly List<ClientIssue> Issues = [];
        private readonly Dictionary<string, string> numbers = [];
        private readonly HashSet<string> withoutContacts = [];

        private static string Key(string value)
        {
            var key = Text(value, 120);
            if (key is null || key != value) throw Invalid();
            return key;
        }

        public void Add(Guid tenant, ClientRecord row)
        {
            var key = Key(row.Reference);
            var client = new ClientKey(key, Number(row.Number), Kind(row.Kind), Name(row.Name));
            if ((numbers.TryGetValue(client.Number, out var owner) && owner != key) ||
                (Clients.TryGetValue(key, out var saved) && saved != client) || withoutContacts.Contains(key))
            {
                Issues.Add(new(row.Line, "ambiguous"));
                return;
            }
            numbers[client.Number] = key;
            Clients[key] = client;
            if (!Links.TryGetValue(key, out var links)) Links[key] = links = [];
            if (row.ContactReference.Length == 0)
            {
                if (links.Count > 0 || row.Contact.Length + row.Email.Length + row.Phone.Length > 0) throw Invalid();
                withoutContacts.Add(key);
                return;
            }
            var reference = Key(row.ContactReference);
            var person = Person(tenant, Guid.Empty, 1, row.Contact, row.Email, row.Phone);
            if (links.Count >= 32 || !links.Add(reference) ||
                (People.TryGetValue(reference, out var other) && other != person))
                Issues.Add(new(row.Line, "ambiguous"));
            else People[reference] = person;
        }
    }

    private static Guid? LocalId(string origin, string reference) =>
        origin == "craftos" && Guid.TryParseExact(reference, "D", out var id) ? id : null;

    public Task<ClientImport> ImportClients(Guid tenantId, string origin, ClientRecord[] rows,
        Func<ClientImport, bool> approve, CancellationToken ct) =>
        InScope<ClientImport>(tenantId, async scope =>
        {
            await AllowConsolidation(scope, ct);
            await NumberLock(tenantId, CustomerSeries, ct);
            var state = await CurrentNumberSeries(tenantId, CustomerSeries, ct);
            if (origin is not ("craftos" or "tooltime") || rows.Length is 0 or > TransferLimit) throw Invalid();
            var batch = new ClientBatch();
            foreach (var row in rows)
            {
                try { batch.Add(tenantId, row); }
                catch (CustomerException e) when (e.Error == CustomerError.Invalid)
                {
                    batch.Issues.Add(new(row.Line, "invalid"));
                }
            }
            if (batch.Issues.Count != 0) return new(0, 0, 0, 0, 0, 0, batch.Issues.ToArray());

            var references = batch.Clients.Keys.Concat(batch.People.Keys).Distinct().ToArray();
            var mapping = await db.Set<ImportLink>().Where(l => l.TenantId == tenantId &&
                l.Origin == origin && references.Contains(l.Reference)).ToDictionaryAsync(l => (l.Kind, l.Reference), ct);
            var people = new Dictionary<string, Guid>();
            var newPeople = new List<Contact>();
            var newClients = new List<Customer>();
            var links = new List<ContactLink>();
            var newKeys = new List<ImportLink>();
            var known = 0;
            var found = new HashSet<Guid>();

            foreach (var (key, input) in batch.People)
            {
                var map = mapping.GetValueOrDefault(("contact", key));
                var local = LocalId(origin, key);
                var id = map?.ContactId ?? local;
                var match = id is null ? null : await People(tenantId).SingleOrDefaultAsync(p => p.Id == id, ct);
                if (match is not null)
                {
                    if (match != input with { Id = match.Id, Revision = match.Revision } || !found.Add(match.Id))
                        batch.Issues.Add(new(rows.First(r => r.ContactReference == key).Line, "contact-conflict"));
                    people.Add(key, match.Id);
                }
                else
                {
                    if (map is not null) throw Conflict();
                    var person = input with { Id = Guid.CreateVersion7() };
                    people.Add(key, person.Id);
                    newPeople.Add(person);
                    newKeys.Add(new(tenantId, origin, "contact", key, null, person.Id, scope.ActorId, DateTime.UtcNow));
                }
            }
            foreach (var (key, input) in batch.Clients)
            {
                var map = mapping.GetValueOrDefault(("customer", key));
                var id = map?.CustomerId ?? LocalId(origin, key);
                var number = input.Number;
                var matches = await Customers(tenantId).Where(c => c.Id == id || c.Number == number).Take(2).ToArrayAsync(ct);
                var expected = batch.Links[key].Select(reference => people[reference]).ToHashSet();
                if (matches.Length != 0)
                {
                    var current = matches[0];
                    if (matches.Length != 1 || current.Id != id || current.Archived || current.Number != input.Number ||
                        current.Kind != input.Kind || current.Name != input.Name ||
                        !expected.SetEquals(await Links(tenantId, current.Id).Select(l => l.ContactId).ToArrayAsync(ct)))
                        batch.Issues.Add(new(rows.First(r => r.Reference == key).Line, "customer-conflict"));
                    else known += expected.Count;
                    continue;
                }
                if (map is not null) throw Conflict();
                if (await Claims(tenantId, CustomerSeries).AnyAsync(x => x == number, ct))
                {
                    batch.Issues.Add(new(rows.First(r => r.Reference == key).Line, "customer-conflict"));
                    continue;
                }
                var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
                var customer = new Customer(tenantId, Guid.CreateVersion7(), number, input.Kind, input.Name,
                    1, false, scope.ActorId, Guid.CreateVersion7(), digest);
                newClients.Add(customer);
                newKeys.Add(new(tenantId, origin, "customer", key, customer.Id, null, scope.ActorId, DateTime.UtcNow));
                links.AddRange(expected.Select(p => new ContactLink(tenantId, customer.Id, p)));
            }
            if (batch.Issues.Count != 0) return new(0, 0, 0, 0, 0, 0, batch.Issues.ToArray());
            ClientNumberContinuation? continuation = null;
            if (state is not null)
            {
                var pattern = Pattern(state);
                var proposed = newClients.Aggregate(state.Floor.Next, (next, client) => pattern.Observe(next, client.Number));
                continuation = new(state.Edition.Revision, state.Edition.Mode, state.Edition.Pattern, state.Edition.Digits,
                    state.Floor.Next, proposed);
            }
            var result = new ClientImport(newClients.Count, batch.Clients.Count - newClients.Count, newPeople.Count,
                people.Count - newPeople.Count, links.Count, known, [], continuation);
            if (approve(result))
            {
                db.AddRange(newClients);
                db.AddRange(newPeople);
                db.AddRange(links);
                db.AddRange(newKeys);
                foreach (var client in newClients)
                {
                    Audit(scope, client.Id, 1, "customer.created");
                    ClaimCustomer(scope, client.Id, new(client.Number, "import"));
                }
                if (continuation is not null) Advance(state, continuation.ProposedNext);
                foreach (var person in newPeople) Audit(scope, person.Id, 1, "contact.created");
                await db.SaveChangesAsync(ct);
            }
            return result;
        }, ct, IsolationLevel.Serializable);
}
