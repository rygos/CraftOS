using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

internal sealed record RegisteredProject(Guid TenantId, Guid Id, Guid CustomerId, Guid CompanyId,
    string Number, string Name, Guid ActorId, DateTime OccurredAt, Guid? RequestId, Guid? RequestMembershipId,
    long? SeriesRevision = null, long? Sequence = null);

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
            var number = OrderNumbers.Manual(input.Number);
            if (input.RequestId == Guid.Empty || input.SeriesRevision < 0 ||
                string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 160 || input.Name.Any(char.IsControl))
                throw new CustomerException(CustomerError.Invalid);
            var name = input.Name.Trim();
            if (input.RequestId is Guid request)
            {
                var prior = await db.Set<RegisteredProject>().AsNoTracking().SingleOrDefaultAsync(p =>
                    p.TenantId == tenantId && p.CompanyId == input.CompanyId && p.ActorId == scope.ActorId &&
                    p.RequestId == request, ct);
                if (prior != null)
                {
                    if (prior.RequestMembershipId != scope.MembershipId || prior.CustomerId != customerId ||
                        (prior.SeriesRevision ?? 0) != (input.SeriesRevision ?? 0) ||
                        (prior.Sequence == null ? prior.Number != number : number != null) || prior.Name != name)
                        throw new CustomerException(CustomerError.Conflict);
                    return Entry(prior);
                }
            }
            var current = await ProjectEditionFor(tenantId, input.CompanyId, "issue", ct);
            if ((input.SeriesRevision ?? 0) != (current?.Revision ?? 0))
                throw new CustomerException(CustomerError.Conflict);
            long? sequence = null;
            if (current?.Mode == "automatic")
            {
                if (input.RequestId == null || number != null) throw new CustomerException(CustomerError.Invalid);
                if (!await sources.CustomNumbers(tenantId, input.CompanyId, ct))
                    throw new CustomerException(CustomerError.Forbidden);
                sequence = await ProjectFloor(tenantId, input.CompanyId, current, ct);
                if (sequence > OrderNumbers.MaxNumber) throw new CustomerException(CustomerError.Conflict);
            }
            else if (number == null) throw new CustomerException(CustomerError.Invalid);
            var now = clock.GetUtcNow().UtcDateTime;
            if (sequence is long issued)
                number = OrderNumbers.Format(current!.Pattern, current.Digits, issued, DateOnly.FromDateTime(now));
            var row = new RegisteredProject(tenantId, Guid.CreateVersion7(), customerId, input.CompanyId,
                number!, name, scope.ActorId, now, input.RequestId, input.RequestId.HasValue ? scope.MembershipId : null,
                current?.Revision, sequence);
            db.Add(row);
            await db.SaveChangesAsync(ct);
            return Entry(row);
        }, ct, project: true, allocation: input.CompanyId);

    public Task<ProjectRecord> Project(Guid tenantId, Guid customerId, Guid projectId, Guid? propertyId,
        CancellationToken ct) => InFile(tenantId, customerId, projectId, null, async (scope, record) =>
    {
        if (propertyId is Guid site)
        {
            var state = await LoadFile(tenantId, record, ct);
            if (state.Sites.TryGetValue(site, out var linked) && !linked.Visible(scope)) throw Unknown();
        }
        return record;
    }, ct);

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
