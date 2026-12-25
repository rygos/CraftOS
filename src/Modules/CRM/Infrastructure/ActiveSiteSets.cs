using System.Text;
using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.CRM;

public sealed partial class CustomerService
{
    // One exact key, same CRM authority/locks as the existing active-site
    // selection. The label reader is invoked only by the protected Projects
    // selection after its site/reader checks, and never re-enters CRM.
    Task<T> IPropertyReferenceReader.WithActiveSiteLabels<T>(Guid tenantId, Guid customerId, Guid siteId,
        Func<CustomerScope, Func<Task<bool>>, Func<Task<ActiveSiteLabels?>>, Task<T>> read, CancellationToken ct) =>
        InScope(tenantId, async scope =>
        {
            if (!scope.Rights.Properties.Read || customerId == Guid.Empty || siteId == Guid.Empty) throw Forbidden();
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.crm_link', {customerId.ToString()}, true),
                       set_config('craftos.crm_properties', 'read', true)
                """, ct);
            await ActiveParty(tenantId, customerId, ct);
            var key = $"{tenantId:N}/{customerId:N}";
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock_shared(hashtext('craftos.active_sites'), hashtext({key}))", ct);

            var open = true;
            var checkedSite = false;
            var activeSite = false;
            var observed = false;
            async Task<bool> Active()
            {
                if (!open || checkedSite) throw Forbidden();
                checkedSite = true;
                activeSite = await Estates(tenantId).AsNoTracking()
                    .AnyAsync(site => site.Id == siteId && site.CustomerId == customerId && !site.Archived, ct);
                return activeSite;
            }

            // The customer row is held FOR SHARE; the active-sites lock
            // protects site availability. Name and revision of a property
            // are read together in one statement, as an online observation.
            async Task<ActiveSiteLabels?> Labels()
            {
                if (!open || !activeSite || observed) throw Forbidden();
                observed = true;
                var observation = await (from customer in Customers(tenantId).AsNoTracking()
                                         join site in Estates(tenantId).AsNoTracking() on customer.Id equals site.CustomerId
                                         where customer.Id == customerId && !customer.Archived &&
                                             site.Id == siteId && !site.Archived
                                         select new ActiveSiteLabels(customer.Id, site.Id, customer.Name,
                                             customer.Revision, site.Name, site.Revision)).SingleOrDefaultAsync(ct);
                if (observation is null || observation.CustomerRevision <= 0 || observation.SiteRevision <= 0 ||
                    !ValidObservedLabel(observation.CustomerName) || !ValidObservedLabel(observation.SiteName))
                    return null;
                return observation;
            }

            try { return await read(scope, Active, Labels); }
            finally { open = false; }
        }, ct, System.Data.IsolationLevel.ReadCommitted);

    private static bool ValidObservedLabel(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 160 || value.Any(char.IsControl)) return false;
        try { _ = new UTF8Encoding(false, true).GetByteCount(value); return true; }
        catch (EncoderFallbackException) { return false; }
    }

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
