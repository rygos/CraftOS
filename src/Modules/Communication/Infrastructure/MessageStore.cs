using System.Data;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Communication.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CraftOS.Communication;

public sealed partial class MessageStore(CommunicationDbContext db, ICustomerLink customers, ITaskDirectory directory,
    TimeProvider clock) : IMessageStore
{
    public Task<MessageEntry> Record(Guid tenantId, Guid customerId, RecordMessage input, CancellationToken ct) =>
        InScope(tenantId, customerId, true, async (scope, messages) =>
        {
            if (!input.CompanyId.HasValue && !scope.Rights.Activity.EditTenantMessages)
                throw new CustomerException(CustomerError.Forbidden);
            if (input.CompanyId.HasValue && !scope.Companies.Any(c => c.Id == input.CompanyId))
                throw new CustomerException(CustomerError.Forbidden);
            if (input.RequestId == Guid.Empty || string.IsNullOrWhiteSpace(input.Subject) || input.Subject.Length > 160 ||
                input.Subject.Any(char.IsControl) || string.IsNullOrWhiteSpace(input.Body) || input.Body.Length > 4096 ||
                input.Body.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
                throw new CustomerException(CustomerError.Invalid);
            var subject = input.Subject.Trim();
            var existing = await messages.SingleOrDefaultAsync(m =>
                m.ActorId == scope.ActorId && m.RequestId == input.RequestId, ct);
            if (existing is not null)
            {
                if (existing.Subject != subject || existing.Body != input.Body || existing.Private != input.Private ||
                    existing.CompanyId != input.CompanyId) throw new CustomerException(CustomerError.Conflict);
                return View(existing);
            }
            var row = new StoredMessage(tenantId, Guid.CreateVersion7(), customerId, input.CompanyId,
                input.CompanyId.HasValue ? "company" : "tenant", subject, input.Body, input.Private, scope.ActorId, DateTime.UtcNow, input.RequestId);
            db.Add(row);
            await db.SaveChangesAsync(ct);
            await db.Entry(row).ReloadAsync(ct);
            return View(row);
        }, ct);

    private static MessageEntry View(StoredMessage m) =>
        new(new(m.Id, m.CustomerId, m.CompanyId, m.Subject, m.Private, m.OccurredAt), m.Body);

    public Task<MessageEntry> Read(Guid tenantId, Guid customerId, Guid id, CancellationToken ct) =>
        InScope(tenantId, customerId, false, async (_, rows) =>
            View(await rows.SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new CustomerException(CustomerError.NotFound)), ct);

    public Task<MessageHistory> History(Guid tenantId, Guid customerId, DateTime? before, Guid? beforeId, CancellationToken ct) =>
        InScope<MessageHistory>(tenantId, customerId, false, async (scope, rows) =>
        {
            if (!scope.Rights.Activity.ReadHistory) throw new CustomerException(CustomerError.Forbidden);
            var total = await rows.LongCountAsync(ct);
            if (before is DateTime at && beforeId is Guid cursor)
                rows = rows.Where(r => r.OccurredAt < at || (r.OccurredAt == at && r.Id.CompareTo(cursor) < 0));
            var items = await rows.OrderByDescending(r => r.OccurredAt).ThenByDescending(r => r.Id).Take(26)
                .Select(r => new MessageHeader(r.Id, r.CustomerId, r.CompanyId, r.Subject, r.Private, r.OccurredAt)).ToArrayAsync(ct);
            return new(items, total);
        }, ct);

    private Task<T> InScope<T>(Guid tenantId, Guid customerId, bool write,
        Func<CustomerScope, IQueryable<StoredMessage>, Task<T>> action, CancellationToken ct, string? task = null) =>
        customers.WithCustomer(tenantId, customerId, write, async scope =>
        {
            var rights = scope.Rights.Activity;
            var allowed = task switch
            {
                null => rights.ReadMessages && (!write || rights.EditMessages),
                "tasks" => rights.ReadInternalTasks,
                "assign" => rights.EditInternalTasks && rights.ReadMessages,
                "finish" => rights.EditInternalTasks,
                _ => false
            };
            if (!allowed)
                throw new CustomerException(CustomerError.Forbidden);
            var companies = scope.Companies.Select(c => c.Id).ToArray();
            var messageWrite = write && task == null;
            var mode = !rights.ReadMessages ? "none" : messageWrite ? "edit" : "read";
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            try
            {
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.tenant_id', {tenantId.ToString()}, true),
                           set_config('craftos.actor_id', {scope.ActorId.ToString()}, true),
                           set_config('craftos.membership_id', {scope.MembershipId.ToString()}, true),
                           set_config('craftos.companies', {string.Join(",", companies)}, true),
                           set_config('craftos.tenant_messages', {(!rights.ReadTenantMessages ? "none" :
                               messageWrite && rights.EditTenantMessages ? "edit" : "read")}, true),
                           set_config('craftos.internal_tasks', {task ?? ""}, true),
                           set_config('craftos.communication', {mode}, true)
                    """, ct);
                var rows = db.Set<StoredMessage>().AsNoTracking()
                    .Where(r => rights.ReadMessages && r.TenantId == tenantId && r.CustomerId == customerId &&
                        ((r.ScopeKind == "tenant" && rights.ReadTenantMessages && r.CompanyId == null) ||
                         (r.ScopeKind == "company" && r.CompanyId.HasValue && companies.Contains(r.CompanyId.Value))) &&
                        (!r.Private || r.ActorId == scope.ActorId));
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
