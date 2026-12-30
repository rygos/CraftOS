using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Tenancy;

public sealed partial class TenantService : IPersonalMembership, ICompanyBinding
{
    async Task<bool> ICompanyBinding.Matches(Guid tenant, Guid company, Guid user, Guid membership, CancellationToken ct)
    {
        // Only within WithOwnMembership's shared tenant lock. Check a single existing link.
        if (actor.TokenMembershipId != null || db.Database.CurrentTransaction == null)
            throw new TenantException(Reason.Forbidden);
        await OpenCompany(tenant, company, ct);
        return await db.Set<Membership>().AnyAsync(m => m.TenantId == tenant && m.Id == membership &&
            m.UserId == user && db.Set<CompanyAccess>().Any(g => g.TenantId == tenant &&
                g.CompanyId == company && g.UserId == user), ct);
    }

    async Task<Guid?> ICompanyBinding.ResolveExactUser(Guid tenant, Guid company, Guid membership, CancellationToken ct)
    {
        if (actor.TokenMembershipId != null || db.Database.CurrentTransaction == null)
            throw new TenantException(Reason.Forbidden);
        await OpenCompany(tenant, company, ct);
        var users = await db.Set<Membership>().Where(m => m.TenantId == tenant && m.Id == membership &&
            db.Set<CompanyAccess>().Any(g => g.TenantId == tenant && g.CompanyId == company && g.UserId == m.UserId))
            .Select(m => m.UserId).Take(2).ToArrayAsync(ct);
        return users is [var user] && user != Guid.Empty ? user : null;
    }

    public Task<CompanyMember[]> MembersForAssignment(Guid tenantId, CancellationToken ct) =>
        InTransaction(async () =>
        {
            if (actor.TokenMembershipId != null) throw new TenantException(Reason.Forbidden);
            await Load(tenantId, false, ct);
            return await db.Set<Membership>().AsNoTracking().Where(m => m.TenantId == tenantId)
                .Select(m => new CompanyMember(m.UserId, m.Id)).ToArrayAsync(ct);
        }, ct);

    public Task<CompanyMember[]> MembersOfCompany(Guid tenantId, Guid companyId, CancellationToken ct) =>
        InTransaction(async () =>
        {
            if (actor.TokenMembershipId != null) throw new TenantException(Reason.Forbidden);
            await Load(tenantId, false, ct);
            await OpenCompany(tenantId, companyId, ct);
            return await CompanyMembers(tenantId, companyId, ct);
        }, ct);

    public async Task<WorkplaceScope> Workplace(Guid tenantId, Guid companyId, bool includeAccounts,
        CancellationToken ct)
    {
        if (actor.TokenMembershipId != null || db.Database.CurrentTransaction == null)
            throw new TenantException(Reason.Forbidden);
        await OpenCompany(tenantId, companyId, ct);
        var branches = await db.Set<Branch>().AsNoTracking()
            .Where(b => b.TenantId == tenantId && b.CompanyId == companyId).OrderBy(b => b.Code)
            .Select(b => new BranchView(b.Id, b.Code, b.Name)).ToArrayAsync(ct);
        var departments = await Departments(tenantId, companyId).OrderBy(d => d.Id)
            .Select(d => new DepartmentView(d.Id, d.Name, d.BranchId)).ToArrayAsync(ct);
        var teams = await Teams(tenantId, companyId).OrderBy(t => t.Name).ThenBy(t => t.Id)
            .Select(t => new TeamView(t.Id, t.Name, t.DepartmentId)).ToArrayAsync(ct);
        return new(branches, departments, teams, includeAccounts ? await CompanyMembers(tenantId, companyId, ct) : []);
    }

    private Task<CompanyMember[]> CompanyMembers(Guid tenantId, Guid companyId, CancellationToken ct) =>
        (from member in db.Set<Membership>()
         join grant in db.Set<CompanyAccess>() on new { member.TenantId, member.UserId }
             equals new { grant.TenantId, grant.UserId }
         where member.TenantId == tenantId && grant.CompanyId == companyId
         orderby member.UserId
         select new CompanyMember(member.UserId, member.Id)).ToArrayAsync(ct);

    public Task<T> WithOwnMembership<T>(Guid tenantId, Func<OwnMembership, Task<T>> read, CancellationToken ct) =>
        InTransaction(async () =>
        {
            if (actor.TokenMembershipId is not null) throw new TenantException(Reason.Forbidden);
            var tenant = await Load(tenantId, false, ct);
            var binding = await db.Set<Membership>().Where(m => m.TenantId == tenantId && m.UserId == actor.UserId)
                .Select(m => m.Id).SingleAsync(ct);
            var companies = await GrantedCompanies(tenantId).OrderBy(g => g.Company.Id).ToArrayAsync(ct);
            var grants = companies.Select(row =>
            {
                var fields = Rights(tenant, row.Grant);
                return new OwnCompanyGrant(row.Company.Id, row.Company.Name, fields.LegalForm, fields.Seat);
            }).ToArray();
            // The shared tenant lock keeps membership and company grants stable until the consumer returns.
            return await read(new(tenantId, tenant.Name, binding, actor.UserId == tenant.CreatorId, grants));
        }, ct);
}
