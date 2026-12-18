using System.Data;
using CraftOS.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CraftOS.Postgres;

public static class ModuleTransactions
{
    public static Task LockSupplier(this DbContext db, Guid tenant, Guid supplier, CancellationToken ct)
    {
        var key = $"{tenant:N}/{supplier:N}";
        return db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtext('craftos.supplier'), hashtext({key}))", ct);
    }

    public static Task LockSupply(this DbContext db, Guid tenant, Guid company, CancellationToken ct)
    {
        var key = $"{tenant:N}/{company:N}";
        return db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtext('craftos.purchase'), hashtext({key}))", ct);
    }

    public static Task<T> RunScoped<T>(this DbContext db, ITenantGate gate, Guid tenantId, string operation,
        Func<ModuleActor, bool> authorize, Func<ModuleActor, Task<T>> action, CancellationToken ct,
        IsolationLevel isolation = IsolationLevel.RepeatableRead) =>
        gate.WithActor(tenantId, async actor =>
        {
            if (tenantId == Guid.Empty || actor.TenantId != tenantId || actor.UserId == Guid.Empty ||
                actor.MembershipId == Guid.Empty || !authorize(actor)) throw ModuleException.Forbidden();
            await using var tx = await db.Database.BeginTransactionAsync(isolation, ct);
            try
            {
                await db.Database.ExecuteSqlAsync($"""
                    SELECT pg_catalog.set_config('craftos.tenant_id', {tenantId.ToString()}, true),
                           pg_catalog.set_config('craftos.actor_id', {actor.UserId.ToString()}, true),
                           pg_catalog.set_config('craftos.membership_id', {actor.MembershipId.ToString()}, true),
                           pg_catalog.set_config('craftos.operation', {operation}, true)
                    """, ct);
                var result = await action(actor);
                await tx.CommitAsync(ct);
                return result;
            }
            catch (Exception e) when (e is DbUpdateConcurrencyException ||
                e.GetBaseException() is PostgresException { SqlState: "23505" or "40001" or "40P01" })
            {
                throw ModuleException.Conflict();
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }, ct);
}
