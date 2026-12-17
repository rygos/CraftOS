using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.CustomerPortal;

public sealed class ContractGrants(CustomerPortalDbContext db, IPortalPrincipal principal) : IContractGrants
{
    private static CustomerException Missing() => new(CustomerError.NotFound);

    private async Task<ContractParty> Lock(Guid tenant, Guid grant, Guid user, CancellationToken ct)
    {
        var rows = await db.Set<CaseGrant>().FromSql($"""
            SELECT * FROM portal.case_grant WHERE tenant_id = {tenant} AND id = {grant}
                AND user_id = {user} AND revoked_at IS NULL FOR SHARE
            """).AsNoTracking().ToArrayAsync(ct);
        if (rows.Length != 1) throw Missing();
        var row = rows[0];
        return new(row.TenantId, row.CustomerId, row.CompanyId, row.OrderId, row.Id, row.UserId);
    }

    public async Task<T> ForRecipient<T>(ContractParty target, Guid actor, Func<Task<T>> action, CancellationToken ct)
    {
        if (actor == target.UserId || target.UserId == Guid.Empty || !await principal.IsEnabled(target.UserId, ct))
            throw Missing();
        return await CaseService.InTransaction(db, target.TenantId, actor, "manage", [target.CompanyId], async () =>
        {
            if (await Lock(target.TenantId, target.GrantId, target.UserId, ct) != target) throw Missing();
            return await action();
        }, ct);
    }

    public Task<T> ForSession<T>(Guid tenantId, Guid grantId, Func<ContractParty, Task<T>> action, CancellationToken ct)
    {
        var user = principal.SessionUser;
        if (user == Guid.Empty || tenantId == Guid.Empty) throw new CustomerException(CustomerError.Forbidden);
        return CaseService.InTransaction(db, tenantId, user, "own", [],
            async () => await action(await Lock(tenantId, grantId, user, ct)), ct);
    }
}
