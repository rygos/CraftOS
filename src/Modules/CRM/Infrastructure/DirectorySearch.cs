using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

public sealed partial class CustomerService
{
    public Task<DirectoryMatches> Directory(Guid tenantId, string terms, int skip, int take, CancellationToken ct) =>
        InScope<DirectoryMatches>(tenantId, async scope =>
        {
            if (string.IsNullOrWhiteSpace(terms) || terms.Length > 120 || skip < 0 || take is < 0 or > 20)
                throw Invalid();
            var active = Customers(tenantId).AsNoTracking().Where(c => !c.Archived);
            var byName = active.Where(c => EF.Functions.ToTsVector("simple", c.Number + " " + c.Name)
                .Matches(EF.Functions.PlainToTsQuery("simple", terms)));
            var contacts = from link in db.Set<ContactLink>()
                           join person in People(tenantId) on new { link.TenantId, Id = link.ContactId }
                               equals new { person.TenantId, person.Id }
                           where link.TenantId == tenantId && EF.Functions.ToTsVector("simple", person.Name)
                               .Matches(EF.Functions.PlainToTsQuery("simple", terms))
                           select new { link.CustomerId, person.Id, person.Name };
            var ids = byName.Select(c => c.Id);
            if (scope.Rights.ReadContacts) ids = ids.Union(contacts.Select(p => p.CustomerId));
            var matches = active.Where(c => ids.Contains(c.Id));
            var total = await matches.CountAsync(ct);
            var page = matches.OrderBy(c => c.Id).Skip(skip).Take(take);
            var rows = scope.Rights.ReadContacts
                ? await page.Select(c => new DirectoryMatch(c.Id, c.Number, c.Name,
                    contacts.Where(p => p.CustomerId == c.Id).OrderBy(p => p.Id)
                        .Select(p => p.Name).FirstOrDefault())).ToArrayAsync(ct)
                : await page.Select(c => new DirectoryMatch(c.Id, c.Number, c.Name, null)).ToArrayAsync(ct);
            return new(total, rows);
        }, ct);
}
