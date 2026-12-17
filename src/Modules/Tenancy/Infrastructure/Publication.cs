using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Tenancy;

public sealed partial class TenantService : IPublicationDirectory
{
    public Task<PublicationSource> Publication(Guid tenantId, Guid companyId, Guid? headerId, CancellationToken ct) =>
        InTransaction(async () =>
        {
            if (actor.TokenMembershipId != null) throw new TenantException(Reason.Forbidden);
            var tenant = await Load(tenantId, false, ct);
            var company = await OpenCompany(tenantId, companyId, ct);
            var rights = Rights(tenant, await MyGrant(tenantId, companyId, ct));
            var projection = await ProjectCompany(company, rights, ct);
            var header = tenant.CreatorId == actor.UserId ? "all" : headerId?.ToString() ?? "none";
            await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.publication', {header}, true)", ct);
            var enabled = features.Licensed(tenantId, companyId, "M36") && await db.Set<CompanyModule>().AnyAsync(m =>
                m.TenantId == tenantId && m.CompanyId == companyId && m.Code == "M36" && m.Enabled, ct);
            if (!enabled) return new PublicationSource(projection, tenant.Revision, false, []);
            var query = db.Set<Letterhead>().AsNoTracking().Where(h => h.TenantId == tenantId && h.CompanyId == companyId);
            if (headerId is Guid id) query = query.Where(h => h.Id == id);
            else if (tenant.CreatorId != actor.UserId) return new PublicationSource(projection, tenant.Revision, true, []);
            var headers = await query.OrderBy(h => h.Id).Select(h => new LetterheadView(h.Id, h.Lines)).ToArrayAsync(ct);
            return new PublicationSource(projection, tenant.Revision, true, headers);
        }, ct);
}
