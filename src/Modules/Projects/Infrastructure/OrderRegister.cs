using System.Data;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using CraftOS.Sales.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CraftOS.Projects;

public sealed partial class OrderRegister(ProjectsDbContext db, ICustomerLink customers,
    IAcceptedOffers offers) : IOrderRegister
{
    public Task<OrderEntry> Register(Guid tenantId, Guid customerId, RegisterOrder input, CancellationToken ct) =>
        InScope(tenantId, customerId, true, async (scope, orders) =>
        {
            if (!scope.Companies.Any(c => c.Id == input.CompanyId)) throw new CustomerException(CustomerError.Forbidden);
            var number = input.Number?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(number) || number.Length > 32 || !char.IsAsciiLetterOrDigit(number[0]) ||
                number.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_')) ||
                string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 160 || input.Title.Any(char.IsControl))
                throw new CustomerException(CustomerError.Invalid);
            var title = input.Title.Trim();
            var existing = await orders.SingleOrDefaultAsync(o => o.CompanyId == input.CompanyId && o.Number == number, ct);
            if (existing is not null)
            {
                if (existing.ActorId != scope.ActorId || existing.Title != title) throw new CustomerException(CustomerError.Conflict);
                return View(existing);
            }
            var row = new RegisteredOrder(tenantId, Guid.CreateVersion7(), customerId, input.CompanyId,
                number, title, scope.ActorId, DateTime.UtcNow);
            db.Add(row);
            await db.SaveChangesAsync(ct);
            await db.Entry(row).ReloadAsync(ct);
            return View(row);
        }, ct, allocation: input.CompanyId);

    private static OrderEntry View(RegisteredOrder o) =>
        new(o.Id, o.CustomerId, o.CompanyId, o.Number, o.Title, o.OccurredAt);

    public Task<OrderEntry> Read(Guid tenantId, Guid customerId, Guid id, CancellationToken ct) =>
        InScope(tenantId, customerId, false, async (scope, rows) =>
        {
            var row = await rows.SingleOrDefaultAsync(r => r.Id == id, ct)
                ?? throw new CustomerException(CustomerError.NotFound);
            return View(row) with { FromQuote = scope.Rights.Activity.ReadOrderBasis &&
                await Origins(tenantId, customerId).AnyAsync(o => o.OrderId == id, ct) };
        }, ct);

    public Task<OrderHistory> History(Guid tenantId, Guid customerId, DateTime? before, Guid? beforeId, CancellationToken ct) =>
        InScope<OrderHistory>(tenantId, customerId, false, async (scope, rows) =>
        {
            if (!scope.Rights.Activity.ReadHistory) throw new CustomerException(CustomerError.Forbidden);
            var total = await rows.LongCountAsync(ct);
            if (before is DateTime at && beforeId is Guid cursor)
                rows = rows.Where(r => r.OccurredAt < at || (r.OccurredAt == at && r.Id.CompareTo(cursor) < 0));
            var items = await rows.OrderByDescending(r => r.OccurredAt).ThenByDescending(r => r.Id).Take(26)
                .Select(r => new OrderEntry(r.Id, r.CustomerId, r.CompanyId, r.Number, r.Title, r.OccurredAt)).ToArrayAsync(ct);
            return new(items, total);
        }, ct);

    private Task<T> InScope<T>(Guid tenantId, Guid customerId, bool write,
        Func<CustomerScope, IQueryable<RegisteredOrder>, Task<T>> action, CancellationToken ct, bool project = false,
        Guid? allocation = null) =>
        customers.WithCustomer(tenantId, customerId, write, async scope =>
        {
            var rights = scope.Rights.Activity;
            if (project ? !rights.ReadProjects || (write && !rights.EditProjects)
                : !rights.ReadOrders || (write && !rights.EditOrders))
                throw new CustomerException(CustomerError.Forbidden);
            var projectAction = project ? (write ? "register" : "directory") : (write ? "edit" : "read");
            var companies = scope.Companies.Select(c => c.Id).ToArray();
            if (allocation is Guid target && !companies.Contains(target))
                throw new CustomerException(CustomerError.Forbidden);
            var isolation = allocation.HasValue ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead;
            await using var tx = await db.Database.BeginTransactionAsync(isolation, ct);
            try
            {
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.tenant_id', {tenantId.ToString()}, true),
                           set_config('craftos.actor_id', {scope.ActorId.ToString()}, true),
                           set_config('craftos.membership_id', {scope.MembershipId.ToString()}, true),
                           set_config('craftos.companies', {string.Join(",", companies)}, true),
                           set_config('craftos.projects', {projectAction}, true)
                    """, ct);
                if (allocation is Guid company)
                {
                    // Read committed gives the next query a fresh snapshot after another allocator commits.
                    var series = tenantId.ToString("D") + "/" + company.ToString("D");
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.projects.orders'), hashtext({series}))", ct);
                }
                var rows = db.Set<RegisteredOrder>().AsNoTracking()
                    .Where(r => r.TenantId == tenantId && r.CustomerId == customerId &&
                        companies.Contains(r.CompanyId));
                var result = await action(scope, rows);
                await tx.CommitAsync(ct);
                return result;
            }
            catch (Exception e) when (e.GetBaseException() is PostgresException { SqlState: "23505" or "40001" or "40P01" })
            {
                throw new CustomerException(CustomerError.Conflict);
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }, ct);
}
