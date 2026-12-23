using CraftOS.Context;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.TimeTracking;

// Invoked by the migrator only, after the EF migration. No runtime policy, role
// membership or source privilege is added. A crash rolls back both the data and
// these single-period owner policies. Readiness stays closed until completion.
public static class PeriodProjectionUpgrade
{
    private sealed record Key(long Position, Guid TenantId, Guid CompanyId, Guid PeriodId);

    public static async Task Complete(TimeTrackingDbContext db, CancellationToken ct = default)
    {
        if (!await db.Database.SqlQueryRaw<bool>("""
            SELECT current_user = 'craftos_time_tracking_owner' AS "Value"
            """).SingleAsync(ct)) throw new InvalidOperationException("The schema owner is required.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Database.SqlQueryRaw<bool>("""
            SELECT to_regclass('time_tracking.period_upgrade') IS NOT NULL AS "Value"
            """).SingleAsync(ct))
        {
            await tx.CommitAsync(ct);
            return;
        }
        try
        {
            await db.Database.ExecuteSqlRawAsync(Open, ct);
            await Upgrade(db, ct);
            await db.Database.ExecuteSqlRawAsync(Close, ct);
            await tx.CommitAsync(ct);
        }
        catch (ModuleException)
        {
            throw new InvalidOperationException("The period history cannot be verified.");
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private static async Task Upgrade(TimeTrackingDbContext db, CancellationToken ct)
    {
        long position = 0;
        (Guid Tenant, Guid Company, Guid Employee, string Month)? chain = null;
        Guid? previous = null;
        Guid root = Guid.Empty;
        while (true)
        {
            var keys = await db.Database.SqlQuery<Key>($"""
                SELECT position AS "Position", tenant_id AS "TenantId", company_id AS "CompanyId", period_id AS "PeriodId"
                  FROM time_tracking.period_upgrade WHERE position > {position}
                 ORDER BY position LIMIT 128
                """).ToListAsync(ct);
            if (keys.Count == 0) break;
            foreach (var key in keys)
            {
                position = key.Position;
                var (_, tenant, company, id) = key;
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.tenant_id', {tenant.ToString()}, true),
                           set_config('craftos.company_id', {company.ToString()}, true),
                           set_config('craftos.period_id', {id.ToString()}, true)
                    """, ct);
                var decision = await db.Set<PeriodDecision>().AsNoTracking().SingleOrDefaultAsync(d =>
                    d.TenantId == tenant && d.CompanyId == company && d.PeriodId == id, ct);
                if (decision is { Approved: false }) continue;
                if (await db.Withdrawals(tenant, company).AnyAsync(w => w.PeriodId == id, ct) ||
                    await db.PeriodConflicts(tenant, company).AnyAsync(f => f.PeriodId == id, ct))
                {
                    if (decision is not null) throw ModuleException.Conflict();
                    continue;
                }

                var p = await db.Periods(tenant, company).SingleAsync(p => p.Id == id, ct);
                if (chain != (tenant, company, p.EmployeeId, p.Month))
                {
                    chain = (tenant, company, p.EmployeeId, p.Month);
                    previous = null;
                    root = p.Id;
                }
                if (p.PreviousId != previous) throw ModuleException.Conflict();
                var source = await db.Set<PeriodSource>().AsNoTracking().SingleAsync(s =>
                    s.TenantId == tenant && s.CompanyId == company && s.PeriodId == id, ct);
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.employee_id', {p.EmployeeId.ToString()}, true)", ct);
                var projections = await PeriodProjectionWriter.Freeze(db, p, source, root, ct);
                db.AddRange(projections);
                db.AddRange(projections.Select(PeriodTransferMetadataModel.Seal));
                if (decision is not null)
                {
                    PeriodProjectionWriter.Enqueue(db, p, decision);
                    previous = p.Id;
                }
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }
        }
    }

    private const string Open = """
        CREATE POLICY upgrade_handoff ON time_tracking.period_submission FOR SELECT TO craftos_time_tracking_owner
            USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND id = nullif(current_setting('craftos.period_id', true), '')::uuid);
        CREATE POLICY upgrade_handoff ON time_tracking.period_decision FOR SELECT TO craftos_time_tracking_owner
            USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid);
        CREATE POLICY upgrade_handoff ON time_tracking.period_conflict FOR SELECT TO craftos_time_tracking_owner
            USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid);
        CREATE POLICY upgrade_handoff ON time_tracking.period_withdrawal FOR SELECT TO craftos_time_tracking_owner
            USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid);
        CREATE POLICY upgrade_handoff ON time_tracking.period_source FOR SELECT TO craftos_time_tracking_owner
            USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid);
        CREATE POLICY upgrade_handoff ON time_tracking.allocation FOR SELECT TO craftos_time_tracking_owner
            USING (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND timesheet_id = nullif(current_setting('craftos.timesheet_id', true), '')::uuid
               AND employee_id = nullif(current_setting('craftos.employee_id', true), '')::uuid);
        CREATE POLICY upgrade_handoff ON time_tracking.period_projection FOR INSERT TO craftos_time_tracking_owner
            WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid);
        CREATE POLICY upgrade_handoff ON time_tracking.period_delivery FOR INSERT TO craftos_time_tracking_owner
            WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid);
        CREATE POLICY upgrade_handoff ON time_tracking.period_transfer_seal_pin FOR INSERT TO craftos_time_tracking_owner
            WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid);
        CREATE POLICY upgrade_handoff ON time_tracking.period_transfer_approval_pin FOR INSERT TO craftos_time_tracking_owner
            WITH CHECK (tenant_id = nullif(current_setting('craftos.tenant_id', true), '')::uuid
               AND company_id = nullif(current_setting('craftos.company_id', true), '')::uuid
               AND period_id = nullif(current_setting('craftos.period_id', true), '')::uuid);
        """;

    private const string Close = """
        DROP POLICY upgrade_handoff ON time_tracking.period_submission;
        DROP POLICY upgrade_handoff ON time_tracking.period_decision;
        DROP POLICY upgrade_handoff ON time_tracking.period_conflict;
        DROP POLICY upgrade_handoff ON time_tracking.period_withdrawal;
        DROP POLICY upgrade_handoff ON time_tracking.period_source;
        DROP POLICY upgrade_handoff ON time_tracking.allocation;
        DROP POLICY upgrade_handoff ON time_tracking.period_projection;
        DROP POLICY upgrade_handoff ON time_tracking.period_delivery;
        DROP POLICY upgrade_handoff ON time_tracking.period_transfer_seal_pin;
        DROP POLICY upgrade_handoff ON time_tracking.period_transfer_approval_pin;
        DROP TABLE time_tracking.period_upgrade;
        """;
}
