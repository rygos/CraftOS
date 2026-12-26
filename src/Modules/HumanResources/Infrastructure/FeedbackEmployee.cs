using System.Data;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IFeedbackEmployee
{
    Task IFeedbackEmployee.WithCurrentFeedbackEmployee(Guid tenant, Guid company, Guid user, Guid membership,
        Func<Guid, Task> complete, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "personnel.read",
            actor => !actor.Owner && actor.UserId == user && actor.MembershipId == membership &&
                company != Guid.Empty && actor.Companies.Count(c => c.Id == company) == 1 &&
                actor.Can("portal.feedback.invite") && actor.Can("crm.customers.read") &&
                actor.Can("projects.orders.read") && actor.Can("crm.feedback.read") && actor.Can("portal.cases.share"),
            async _ =>
            {
                var key = $"{tenant:N}/{company:N}";
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.company_id', {company.ToString()}, true),
                           pg_advisory_xact_lock_shared(hashtext('craftos.personnel'), hashtext({key}))
                    """, ct);

                // The latest revision must be selected before filtering by membership
                // or activity. A former assignment must never reappear after a transfer.
                var matches = await Current(tenant, company)
                    .Where(r => r.MembershipId == membership && r.Active)
                    .Select(r => r.EmployeeId).Take(2).ToArrayAsync(ct);
                if (matches is not [var employee] || employee == Guid.Empty)
                    throw ModuleException.Forbidden();
                await complete(employee);
                return true;
            }, ct, IsolationLevel.ReadCommitted);
}
