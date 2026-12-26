using System.Data;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using CraftOS.Sales.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CraftOS.Projects;

public sealed partial class OrderRegister(ProjectsDbContext db, ICustomerLink customers, IAcceptedOffers offers,
    ICustomerAccess access, ICustomers clients, IProjectSources sources, IConfirmationPrinter printer,
    IPropertyReferenceReader properties, ICalculations calculations, TimeProvider clock, IContractGrants contractGrants,
    IInspectionSeal inspectionSeal)
    : IOrderRegister
{
    public async Task<OrderEntry> Register(Guid tenantId, Guid customerId, RegisterOrder input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 160 || input.Title.Any(char.IsControl))
            throw new CustomerException(CustomerError.Invalid);
        var title = input.Title.Trim();
        var number = OrderNumbers.Manual(string.IsNullOrWhiteSpace(input.Number) ? null : input.Number);
        if (number == null ? input.RequestId is null || input.RequestId == Guid.Empty : input.RequestId != null)
            throw new CustomerException(CustomerError.Invalid);
        return await InScope(tenantId, customerId, true, async (scope, orders) =>
        {
            if (number == null)
            {
                var prior = await db.Set<NumberAssignment>().AsNoTracking().SingleOrDefaultAsync(i =>
                    i.TenantId == tenantId && i.CompanyId == input.CompanyId && i.ActorId == scope.ActorId &&
                    i.RequestId == input.RequestId, ct);
                if (prior != null)
                {
                    var existing = await orders.SingleOrDefaultAsync(o => o.Id == prior.OrderId, ct);
                    if (existing == null || existing.Title != title) throw new CustomerException(CustomerError.Conflict);
                    return View(existing);
                }
            }
            else
            {
                var existing = await orders.SingleOrDefaultAsync(o => o.CompanyId == input.CompanyId && o.Number == number, ct);
                if (existing != null)
                {
                    if (existing.ActorId != scope.ActorId || existing.Title != title ||
                        await Origins(tenantId, customerId).AnyAsync(o => o.OrderId == existing.Id, ct) ||
                        await db.Set<NumberAssignment>().AnyAsync(a => a.TenantId == tenantId &&
                            a.OrderId == existing.Id && a.Sequence != null, ct))
                        throw new CustomerException(CustomerError.Conflict);
                    return View(existing);
                }
            }
            var (row, _) = await Allocate(scope, input.CompanyId, customerId, title, input.RequestId, number,
                input.SeriesRevision, false, ct);
            await db.SaveChangesAsync(ct);
            await db.Entry(row).ReloadAsync(ct);
            return View(row);
        }, ct, allocation: input.CompanyId);
    }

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
            return await Transaction(scope, projectAction, () =>
            {
                var rows = db.Set<RegisteredOrder>().AsNoTracking().Where(r => r.TenantId == tenantId &&
                    r.CustomerId == customerId && companies.Contains(r.CompanyId));
                return action(scope, rows);
            }, ct, allocation);
        }, ct);

    private async Task<T> Transaction<T>(CustomerScope scope, string mode, Func<Task<T>> action,
        CancellationToken ct, Guid? allocation = null, string? projectChange = null, bool currentPlan = false)
    {
        var tenantId = scope.TenantId;
        var companies = scope.Companies.Select(c => c.Id).ToArray();
        var projectAction = mode is "configure" or "confirm" ? "edit" : mode;
        if (allocation is Guid target && !companies.Contains(target))
            throw new CustomerException(CustomerError.Forbidden);
        var isolation = allocation.HasValue || currentPlan ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead;
        await using var tx = await db.Database.BeginTransactionAsync(isolation, ct);
        try
        {
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.tenant_id', {tenantId.ToString()}, true),
                       set_config('craftos.actor_id', {scope.ActorId.ToString()}, true),
                       set_config('craftos.membership_id', {scope.MembershipId.ToString()}, true),
                       set_config('craftos.companies', {string.Join(",", companies)}, true),
                       set_config('craftos.projects', {projectAction}, true),
                       set_config('craftos.project_change', {projectChange ?? ""}, true),
                       set_config('craftos.order_settings', {(mode == "configure" ? "allow" : "deny")}, true),
                       set_config('craftos.order_issue', {(mode == "confirm" ? "allow" : "deny")}, true)
                """, ct);
            if (allocation is Guid company)
            {
                // Read committed gives the next query a fresh snapshot after another allocator commits.
                var series = tenantId.ToString("D") + "/" + company.ToString("D");
                await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '5s'", ct);
                var key = mode is "directory" or "register" ? "craftos.projects.projects" : "craftos.projects.orders";
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock(hashtext({key}), hashtext({series}))", ct);
            }
            var result = await action();
            await tx.CommitAsync(ct);
            return result;
        }
        catch (Exception e) when (e.GetBaseException() is PostgresException
            { SqlState: "23505" or "40001" or "40P01" or "55P03" })
        {
            throw new CustomerException(CustomerError.Conflict);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }
}
