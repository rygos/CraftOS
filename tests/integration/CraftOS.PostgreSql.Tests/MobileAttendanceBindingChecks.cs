using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

// Exercises real runtime role/table constraints on a disposable migrated fixture; the
// HTTP smoke separately verifies genuine device authorization and correction.
internal static class MobileAttendanceBindingChecks
{
    private sealed record OwnActor(ModuleActor Actor, Guid Employee) : ITenantGate, IOwnTimeEmployee
    {
        public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
            tenantId == Actor.TenantId ? action(Actor) : throw ModuleException.Missing();
        public Task<Guid?> Resolve(Guid tenant, Guid company, CancellationToken ct) => Task.FromResult<Guid?>(Employee);
    }

    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        var tenant = Guid.NewGuid(); var company = Guid.NewGuid(); var employee = Guid.NewGuid();
        var user = Guid.NewGuid(); var member = Guid.NewGuid(); var device = Guid.NewGuid();
        var access = new OwnActor(new(tenant, user, member, false,
            new HashSet<string> { "timetracking.self.read", "timetracking.self.write" }, [new(company, "Testbetrieb")]), employee);
        await using var db = new TimeTrackingDbContext(TimeTrackingDbContext.Configure(connectionString));
        await db.Database.OpenConnectionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        Assert.True(await db.Database.SqlQueryRaw<bool>("SELECT time_tracking.mobile_attendance_grants_ok() AS \"Value\"").SingleAsync(ct));
        var own = new OwnTimesheets(db, access, access);
        var web = new RecordOwnTime(Guid.NewGuid(), "2032-01-03T08:00:00Z", "2032-01-03T09:00:00Z",
            [new("Work", "2032-01-03T08:00:00Z", "2032-01-03T09:00:00Z")]);
        var original = await own.Record(tenant, company, web, ct);
        Assert.True(original.Created);

        async Task InScope(Func<Task> action, Guid? person = null, string operation = "time_tracking.mobile_receipt", Guid? operationId = null)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlAsync($"""
                SELECT pg_catalog.set_config('craftos.tenant_id', {tenant.ToString()}, true),
                       pg_catalog.set_config('craftos.company_id', {company.ToString()}, true),
                       pg_catalog.set_config('craftos.employee_id', {(person ?? employee).ToString()}, true),
                       pg_catalog.set_config('craftos.actor_id', {user.ToString()}, true),
                       pg_catalog.set_config('craftos.membership_id', {member.ToString()}, true),
                       pg_catalog.set_config('craftos.mobile_device', {device.ToString()}, true),
                       pg_catalog.set_config('craftos.operation', {operation}, true),
                       pg_catalog.set_config('craftos.mobile_operation', {operationId?.ToString() ?? string.Empty}, true)
                """, ct);
            await action();
            await tx.CommitAsync(ct);
        }

        async Task Claim(Guid operation)
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_catalog.set_config('craftos.mobile_operation', {operation.ToString()}, true)", ct);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO time_tracking.mobile_attendance_conflict_claim (tenant_id,company_id,employee_id,operation_id)
                VALUES ({tenant},{company},{employee},{operation})
                """, ct);
        }
        async Task Receipt(Guid operation, Guid? sheet)
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_catalog.set_config('craftos.mobile_operation', {operation.ToString()}, true)", ct);
            var digest = new string('A', 64);
            if (sheet is Guid id)
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO time_tracking.mobile_attendance_receipt
                    (tenant_id,company_id,employee_id,operation_id,user_id,membership_id,device_id,capture_revision,digest,timesheet_id)
                    VALUES ({tenant},{company},{employee},{operation},{user},{member},{device},1,{digest},{id})
                    """, ct);
            else
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO time_tracking.mobile_attendance_receipt
                    (tenant_id,company_id,employee_id,operation_id,user_id,membership_id,device_id,capture_revision,digest,timesheet_id)
                    VALUES ({tenant},{company},{employee},{operation},{user},{member},{device},1,{digest},NULL)
                    """, ct);
        }
        async Task Reject(Func<Task> action, string constraint)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => InScope(action));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
            Assert.Equal(constraint, error.ConstraintName);
        }

        // Deliberate direct SQL integrity attempts are confined to this test
        // database. They are not a substitute for application authorization.
        await Reject(() => Receipt(Guid.NewGuid(), original.Sheet.Id), "fk_mobile_attendance_timesheet_request");
        await Reject(() => Receipt(Guid.NewGuid(), null), "fk_mobile_attendance_receipt_claim");
        await Reject(() => Claim(Guid.NewGuid()), "fk_mobile_attendance_claim_receipt");
        await InScope(() => Receipt(web.RequestId, original.Sheet.Id));
        await Reject(() => Claim(web.RequestId), "fk_mobile_attendance_claim_receipt");

        var conflict = new RecordOwnTime(Guid.NewGuid(), "2032-01-03T09:00:00Z", "2032-01-03T10:00:00Z",
            [new("Work", "2032-01-03T09:00:00Z", "2032-01-03T10:00:00Z")]);
        await InScope(async () => { await Claim(conflict.RequestId); await Receipt(conflict.RequestId, null); });
        await InScope(async () =>
        {
            Assert.Equal(1, await db.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM time_tracking.mobile_attendance_conflict_claim
                WHERE operation_id = {conflict.RequestId}
                """).SingleAsync(ct));
            // Legacy writer's record scope can see only the four-ID claim,
            // never a mobile receipt/digest, even on the own employee.
            Assert.Empty(await db.Database.SqlQuery<string>($"""
                SELECT digest AS "Value" FROM time_tracking.mobile_attendance_receipt WHERE operation_id = {conflict.RequestId}
                """).ToArrayAsync(ct));
        }, operation: "time_tracking.record", operationId: conflict.RequestId);
        // Even the same employee cannot enumerate claims without the exact
        // requested UUID in the transaction scope.
        await InScope(async () =>
        {
            Assert.Equal(0, await db.Database.SqlQueryRaw<int>(
                "SELECT count(*)::int AS \"Value\" FROM time_tracking.mobile_attendance_conflict_claim").SingleAsync(ct));
        }, operation: "time_tracking.record");
        await InScope(async () =>
        {
            Assert.Equal(0, await db.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM time_tracking.mobile_attendance_conflict_claim
                WHERE operation_id = {conflict.RequestId}
                """).SingleAsync(ct));
        }, person: Guid.NewGuid(), operation: "time_tracking.record", operationId: conflict.RequestId);
        // A runtime-role attempt to append a reservation through the legacy
        // writer or outside the exact operation scope must fail authorization.
        var unrelated = Guid.NewGuid();
        Task InsertUnrelatedClaim() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO time_tracking.mobile_attendance_conflict_claim (tenant_id,company_id,employee_id,operation_id)
            VALUES ({tenant},{company},{employee},{unrelated})
            """, ct);
        var webWrite = await Assert.ThrowsAsync<PostgresException>(() => InScope(InsertUnrelatedClaim,
            operation: "time_tracking.record", operationId: unrelated));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, webWrite.SqlState);
        var wrongOperation = await Assert.ThrowsAsync<PostgresException>(() => InScope(InsertUnrelatedClaim,
            operationId: conflict.RequestId));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, wrongOperation.SqlState);
        var delete = await Assert.ThrowsAsync<PostgresException>(() => InScope(() => db.Database.ExecuteSqlAsync($"""
            DELETE FROM time_tracking.mobile_attendance_receipt WHERE operation_id = {conflict.RequestId}
            """, ct), operationId: conflict.RequestId));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, delete.SqlState);
        Assert.Equal(Failure.Conflict, (await Assert.ThrowsAsync<ModuleException>(
            () => own.Record(tenant, company, conflict, ct))).Failure);
        var retry = await own.Record(tenant, company, web, ct);
        Assert.False(retry.Created);
        Assert.Equal(original.Sheet.Id, retry.Sheet.Id);
        var replacement = await own.Record(tenant, company, conflict with { RequestId = Guid.NewGuid() }, ct);
        Assert.True(replacement.Created);
        Assert.NotEqual(original.Sheet.Id, replacement.Sheet.Id);
        var other = access with { Employee = Guid.NewGuid() };
        Assert.True((await new OwnTimesheets(db, other, other).Record(tenant, company, conflict, ct)).Created);
        await VerifyPolicyDrift(db, ct);
    }

    private static async Task VerifyPolicyDrift(TimeTrackingDbContext db, CancellationToken ct)
    {
        await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        string[] mutations =
        [
            "ALTER POLICY read_mobile_attendance_claim ON time_tracking.mobile_attendance_conflict_claim USING (true)",
            "ALTER POLICY append_mobile_attendance_claim ON time_tracking.mobile_attendance_conflict_claim TO PUBLIC",
            "ALTER POLICY read_mobile_attendance_receipt ON time_tracking.mobile_attendance_receipt USING (true)",
            "CREATE POLICY extra_mobile_read ON time_tracking.mobile_attendance_receipt FOR SELECT TO craftos_host_runtime USING (false)",
            "ALTER TABLE time_tracking.mobile_attendance_receipt NO FORCE ROW LEVEL SECURITY",
            "GRANT SELECT ON time_tracking.mobile_attendance_conflict_claim TO craftos_host_runtime",
            "GRANT SELECT (operation_id) ON time_tracking.mobile_attendance_conflict_claim TO PUBLIC",
            "GRANT INSERT (conflict_operation_id) ON time_tracking.mobile_attendance_receipt TO craftos_host_runtime",
            "ALTER TABLE time_tracking.mobile_attendance_receipt DROP CONSTRAINT fk_mobile_attendance_timesheet_request",
            "ALTER TABLE time_tracking.mobile_attendance_conflict_claim ALTER CONSTRAINT fk_mobile_attendance_claim_receipt NOT DEFERRABLE",
            "ALTER INDEX time_tracking.uq_mobile_attendance_timesheet_request RENAME TO probe_mobile_attendance_timesheet_request"
        ];
        foreach (var mutation in mutations)
        {
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await db.Database.ExecuteSqlRawAsync("SET LOCAL ROLE craftos_time_tracking_owner", ct);
                await db.Database.ExecuteSqlRawAsync(mutation, ct);
                await db.Database.ExecuteSqlRawAsync("SET LOCAL ROLE craftos_host_runtime", ct);
                Assert.False(await db.Database.SqlQueryRaw<bool>("SELECT time_tracking.mobile_attendance_grants_ok() AS \"Value\"").SingleAsync(ct));
                await tx.RollbackAsync(ct);
            }
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            try
            {
                Assert.True(await db.Database.SqlQueryRaw<bool>("SELECT time_tracking.mobile_attendance_grants_ok() AS \"Value\"").SingleAsync(ct));
            }
            finally { await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct); }
        }
    }
}
