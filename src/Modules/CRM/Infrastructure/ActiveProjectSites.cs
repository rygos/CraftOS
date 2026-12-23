using System.Data;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

public sealed partial class CustomerService : IActiveProjectSites
{
    Task<T> IActiveProjectSites.WithSites<T>(Guid tenant, Guid company,
        Func<CustomerScope, Func<Guid, Guid[], Task>, Task<T>> action, CancellationToken ct) =>
        InScope(tenant, scope =>
        {
            if (!scope.Rights.Properties.Read || !scope.Rights.Activity.ReadProjects ||
                !scope.Rights.Activity.ReadOrders || !scope.Rights.Activity.ReadProjectTime ||
                !scope.Companies.Any(c => c.Id == company)) throw Forbidden();

            async Task RequireActive(Guid customer, Guid[] sites)
            {
                if (customer == Guid.Empty || sites.Length == 0) throw Missing();
                // The caller already holds a shared personnel lock on a different connection.
                // Bound nested waits without increasing a shorter installation timeout.
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('lock_timeout', '1500ms', true)
                     WHERE current_setting('lock_timeout')::interval NOT BETWEEN interval '1 ms' AND interval '1500 ms';
                    SELECT set_config('craftos.crm_link', {customer.ToString()}, true),
                           set_config('craftos.crm_properties', 'read', true)
                    """, ct);
                await ActiveParty(tenant, customer, ct);
                var key = $"{tenant:N}/{customer:N}";
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.active_sites'), hashtext({key}))", ct);
                if (await Estates(tenant).AsNoTracking().CountAsync(p =>
                    p.CustomerId == customer && !p.Archived && sites.Contains(p.Id), ct) != sites.Length)
                    throw Missing();
            }
            return action(scope, RequireActive);
        }, ct, IsolationLevel.ReadCommitted);
}
