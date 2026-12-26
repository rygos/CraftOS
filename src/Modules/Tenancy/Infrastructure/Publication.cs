using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Tenancy;

public sealed partial class TenantService : IPublicationDirectory
{
    public Task<PublicationSource> Publication(Guid tenantId, Guid companyId, Guid? headerId, CancellationToken ct) =>
        db.Database.CurrentTransaction != null ? HeldPublication(tenantId, companyId, headerId, ct) :
        InTransaction(async () =>
        {
            if (actor.TokenMembershipId != null) throw new TenantException(Reason.Forbidden);
            var tenant = await Load(tenantId, false, ct);
            var company = await OpenCompany(tenantId, companyId, ct);
            var rights = Rights(tenant, await MyGrant(tenantId, companyId, ct));
            var projection = await ProjectCompany(company, rights, ct);
            var header = tenant.CreatorId == actor.UserId ? "all" : headerId?.ToString() ?? "none";
            await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.publication', {header}, true)", ct);
            var enabled = await PublicationEnabled(tenantId, companyId, ct);
            if (!enabled) return new PublicationSource(projection, tenant.Revision, false, []);
            var query = db.Set<Letterhead>().AsNoTracking().Where(h => h.TenantId == tenantId && h.CompanyId == companyId);
            if (headerId is Guid id) query = query.Where(h => h.Id == id);
            else if (tenant.CreatorId != actor.UserId) return new PublicationSource(projection, tenant.Revision, true, []);
            var headers = await query.OrderBy(h => h.Id).Select(h => new LetterheadView(h.Id, h.Lines)).ToArrayAsync(ct);
            return new PublicationSource(projection, tenant.Revision, true, headers);
        }, ct);

    private async Task<bool> PublicationEnabled(Guid tenantId, Guid companyId, CancellationToken ct) =>
        features.Licensed(tenantId, companyId, "M36") && await db.Set<CompanyModule>().AnyAsync(m =>
            m.TenantId == tenantId && m.CompanyId == companyId && m.Code == "M36" && m.Enabled, ct);

    // WithOwnMembership holds the tenant row FOR SHARE until the consuming module commits.
    // Reuse only that same actor's unselected company scope. No headers or private fields here.
    private async Task<PublicationSource> HeldPublication(Guid tenantId, Guid companyId, Guid? headerId,
        CancellationToken ct)
    {
        if (actor.TokenMembershipId != null || headerId != null || actor.UserId == Guid.Empty ||
            !await db.Database.SqlQuery<bool>($"""
                SELECT current_setting('craftos.tenant_id', true) = {tenantId.ToString()}
                    AND current_setting('craftos.actor_id', true) = {actor.UserId.ToString()}
                    AND nullif(current_setting('craftos.company_id', true), '') IS NULL
                    AND nullif(current_setting('craftos.publication', true), '') IS NULL AS "Value"
                """).SingleAsync(ct))
            throw new TenantException(Reason.Forbidden);
        var tenant = await Load(tenantId, false, ct);
        var company = await OpenCompany(tenantId, companyId, ct);
        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT set_config('craftos.publication', 'none', true)", ct);
            return new(new(company.Id, company.Name, null, null), tenant.Revision,
                await PublicationEnabled(tenantId, companyId, ct), []);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("""
                SELECT set_config('craftos.publication', '', true), set_config('craftos.company_id', '', true)
                """, ct);
        }
    }
}
