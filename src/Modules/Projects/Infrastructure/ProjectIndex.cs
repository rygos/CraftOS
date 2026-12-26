using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

public sealed partial class OrderRegister
{
    public Task<ProjectIndex> Browse(Guid tenantId, bool orders, Guid? companyId, string? term, Guid? after,
        CancellationToken ct) => customers.WithDirectory(tenantId, (scope, names) =>
    {
        var a = scope.Rights.Activity;
        if (orders ? !a.ReadOrders : !a.ReadProjects) throw Denied();
        var companies = scope.Companies.Select(c => c.Id).ToArray();
        if (companyId is Guid filter && !companies.Contains(filter)) throw Unknown();
        if (term?.Length > 160 || term?.Any(char.IsControl) == true) throw BadPlan();
        var search = term?.Trim().ToLowerInvariant();
        return Transaction<ProjectIndex>(scope, orders ? "read" : "directory", async () =>
        {
            RegisterItem[] rows;
            if (orders)
            {
                var query = db.Set<RegisteredOrder>().AsNoTracking()
                    .Where(o => o.TenantId == tenantId && companies.Contains(o.CompanyId));
                if (companyId != null) query = query.Where(o => o.CompanyId == companyId);
                if (after is Guid cursor) query = query.Where(o => o.Id.CompareTo(cursor) < 0);
                if (search is { Length: > 0 })
                    query = query.Where(o => o.Number.ToLower().Contains(search) || o.Title.ToLower().Contains(search));
                var page = await query.OrderByDescending(o => o.Id).Take(26).Select(o => new
                {
                    Row = o,
                    Linked = db.Set<OrderOrigin>().Any(r => r.TenantId == tenantId && r.OrderId == o.Id),
                    Issued = db.Set<SavedLetter>().Any(r => r.TenantId == tenantId && r.OrderId == o.Id)
                }).ToArrayAsync(ct);
                rows = page.Select(p => new RegisterItem(p.Row.Id, p.Row.CompanyId, p.Row.CustomerId, p.Row.Number,
                    p.Row.Title, p.Row.OccurredAt, p.Issued, p.Linked && a.ReadOrderBasis,
                    scope.Rights.ReadAddresses && (!p.Linked || a.ReadOrderBasis), "", false,
                    a.ReadContracts && (!p.Linked || a.ReadOrderBasis))).ToArray();
            }
            else
            {
                var query = db.Set<RegisteredProject>().AsNoTracking()
                    .Where(p => p.TenantId == tenantId && companies.Contains(p.CompanyId));
                if (companyId != null) query = query.Where(p => p.CompanyId == companyId);
                if (after is Guid cursor) query = query.Where(p => p.Id.CompareTo(cursor) < 0);
                if (search is { Length: > 0 })
                    query = query.Where(p => p.Number.ToLower().Contains(search) || p.Name.ToLower().Contains(search));
                rows = await query.OrderByDescending(p => p.Id).Take(26)
                    .Select(p => new RegisterItem(p.Id, p.CompanyId, p.CustomerId, p.Number, p.Name, p.OccurredAt,
                        db.Set<ProjectRevision>().Any(r => r.TenantId == tenantId && r.ProjectId == p.Id &&
                            r.Kind == "close"), false, false, "", false, false)).ToArrayAsync(ct);
            }
            var directory = (await names(rows.Take(25).Select(r => r.CustomerId).Distinct().ToArray()))
                .ToDictionary(c => c.Id);
            var results = rows.Take(25).Select(row =>
            {
                if (!directory.TryGetValue(row.CustomerId, out var customer)) throw Unknown();
                return row with { Customer = customer.Name, Archived = customer.Archived };
            }).ToArray();
            return new(results, rows.Length > 25 ? rows[24].Id : null,
                scope.Companies.Select(c => new ProjectCompany(c.Id, c.Name)).ToArray(),
                a.ReadProjects, a.ReadOrders, a.EditProjects, a.EditOrders, a.ManageOrderNumbers, a.ShareCase, orders,
                scope.Creator && a.ReadProjects && a.EditProjects);
        }, ct);
    }, ct);
}
