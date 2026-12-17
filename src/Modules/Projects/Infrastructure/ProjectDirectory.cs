using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

internal sealed record RegisteredProject(Guid TenantId, Guid Id, Guid CustomerId, Guid CompanyId,
    string Number, string Name, Guid ActorId, DateTime OccurredAt);

public sealed partial class OrderRegister : IProjectDirectory
{
    private IQueryable<RegisteredProject> Projects(CustomerScope scope, Guid customerId)
    {
        var companies = scope.Companies.Select(c => c.Id).ToArray();
        return db.Set<RegisteredProject>().AsNoTracking()
            .Where(p => p.TenantId == scope.TenantId && p.CustomerId == customerId && companies.Contains(p.CompanyId));
    }

    private static ProjectRecord Entry(RegisteredProject row) =>
        new(row.Id, row.CustomerId, row.CompanyId, row.Number, row.Name);

    public Task<ProjectRecord> Create(Guid tenantId, Guid customerId, NewProject input, CancellationToken ct) =>
        InScope(tenantId, customerId, true, async (scope, _) =>
        {
            if (!scope.Companies.Any(c => c.Id == input.CompanyId)) throw new CustomerException(CustomerError.Forbidden);
            var number = input.Number?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(number) || number.Length > 32 || !char.IsAsciiLetterOrDigit(number[0]) ||
                number.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_')) ||
                string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 160 || input.Name.Any(char.IsControl))
                throw new CustomerException(CustomerError.Invalid);
            var row = new RegisteredProject(tenantId, Guid.CreateVersion7(), customerId, input.CompanyId,
                number, input.Name.Trim(), scope.ActorId, DateTime.UtcNow);
            db.Add(row);
            await db.SaveChangesAsync(ct);
            return Entry(row);
        }, ct, project: true);

    public Task<ProjectRecord> Project(Guid tenantId, Guid customerId, Guid projectId, CancellationToken ct) =>
        InScope(tenantId, customerId, false, async (scope, _) =>
            Entry(await Projects(scope, customerId).SingleOrDefaultAsync(p => p.Id == projectId, ct)
                ?? throw new CustomerException(CustomerError.NotFound)), ct, project: true);

    public Task<ProjectPage> List(Guid tenantId, Guid customerId, Guid? after, CancellationToken ct) =>
        InScope(tenantId, customerId, false, async (scope, _) =>
        {
            var rows = Projects(scope, customerId);
            if (after is Guid cursor) rows = rows.Where(p => p.Id.CompareTo(cursor) > 0);
            var page = await rows.OrderBy(p => p.Id).Take(26).ToArrayAsync(ct);
            return new ProjectPage(page.Take(25).Select(Entry).ToArray(), page.Length > 25 ? page[24].Id : null,
                scope.Rights.Activity.EditProjects, scope.Companies.Select(c => new ProjectCompany(c.Id, c.Name)).ToArray());
        }, ct, project: true);
}
