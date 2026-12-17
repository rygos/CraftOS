using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Tenancy;

public sealed partial class TenantService : IPersonalMembership
{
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
            return await (from member in db.Set<Membership>()
                          join grant in db.Set<CompanyAccess>() on new { member.TenantId, member.UserId }
                              equals new { grant.TenantId, grant.UserId }
                          where member.TenantId == tenantId && grant.CompanyId == companyId
                          orderby member.UserId
                          select new CompanyMember(member.UserId, member.Id)).ToArrayAsync(ct);
        }, ct);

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
