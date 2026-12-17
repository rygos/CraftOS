using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Tenancy;

public sealed partial class TenantService : ITenantAudit
{
    public Task<TenantEvent[]> ReadChanges(Guid tenantId, long before, CancellationToken ct) => InTransaction(async () =>
    {
        var tenant = await Load(tenantId, false, ct);
        if (actor.TokenMembershipId is not null || tenant.CreatorId != actor.UserId)
            throw new TenantException(Reason.Forbidden);
        await db.Database.ExecuteSqlAsync($"SELECT pg_catalog.set_config('craftos.audit_reader', 'tenancy', true)", ct);
        return await db.Database.SqlQuery<TenantEvent>($"""
            SELECT revision AS "Revision", occurred_at AS "OccurredAt", actor_id AS "ActorId",
                subject_id AS "SubjectId", company_id AS "CompanyId", action AS "Action"
            FROM tenancy.audit_timeline
            WHERE tenant_id = {tenantId} AND revision < {before}
            ORDER BY revision DESC LIMIT 26
            """).ToArrayAsync(ct);
    }, ct);
}
