using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.CRM;

public sealed partial class CustomerService
{
    // Hold all active customers and their site sets while Projects checks only sites visible to this actor.
    Task<T> IPropertyReferenceReader.WithActiveSiteSets<T>(Guid tenantId, Guid[] customers,
        Func<CustomerScope, IReadOnlyDictionary<Guid, ActiveSiteSet>, Task<T>> read, CancellationToken ct) =>
        InScope(tenantId, async scope =>
        {
            if (!scope.Rights.Properties.Read) throw Forbidden();
            if (customers.Length is 0 or > 27 || customers.Contains(Guid.Empty)) throw Forbidden();
            var active = new Dictionary<Guid, ActiveSiteSet>();
            foreach (var customer in customers.Distinct().Order())
            {
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.crm_link', {customer.ToString()}, true),
                           set_config('craftos.crm_properties', 'read', true)
                    """, ct);
                try { await ActiveParty(tenantId, customer, ct); }
                catch (CustomerException e) when (e.Error == CustomerError.NotFound) { continue; }
                var key = $"{tenantId:N}/{customer:N}";
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.active_sites'), hashtext({key}))", ct);
                active.Add(customer, ids => Sites(customer, ids));
            }

            async Task<Guid[]> Sites(Guid customer, Guid[] ids)
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.crm_link', {customer.ToString()}, true)", ct);
                return await Estates(tenantId).AsNoTracking()
                    .Where(p => p.CustomerId == customer && !p.Archived && ids.Contains(p.Id))
                    .Select(p => p.Id).ToArrayAsync(ct);
            }

            return await read(scope, active);
        }, ct, System.Data.IsolationLevel.ReadCommitted);
}
