using System.Globalization;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static class OwnTimesheetChecks
{
    // Only in the runner's empty, non-pooled test database. DDL and application
    // queries use separate, non-privileged roles. No fixed passwords or host logins.
    internal static async Task MigrateAsync(TimeTrackingDbContext db, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE ROLE craftos_time_tracking_owner NOLOGIN;
            CREATE ROLE craftos_host_runtime NOLOGIN;
            CREATE SCHEMA time_tracking AUTHORIZATION craftos_time_tracking_owner;
            GRANT USAGE ON SCHEMA time_tracking TO craftos_host_runtime;
            SET ROLE craftos_time_tracking_owner;
            """, ct);
        await db.Database.MigrateAsync("20261221212611_InitialTimeTracking", ct);
        // The original isolated store had no runtime grants or request IDs. Seed one such row
        // in the disposable fixture before upgrading, then read it through the runtime service.
        var tenant = Guid.NewGuid();
        var company = Guid.NewGuid();
        var employee = Guid.NewGuid();
        var id = Guid.NewGuid();
        var start = new DateTime(2027, 1, 4, 23, 59, 59, DateTimeKind.Utc).AddTicks(9999999);
        await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO time_tracking.timesheet (tenant_id, company_id, employee_id, id, start_utc_ticks, end_utc_ticks)
                VALUES ({tenant}, {company}, {employee}, {id}, {start.Ticks}, {start.Ticks + 1});
            INSERT INTO time_tracking.time_entry
                (tenant_id, company_id, employee_id, timesheet_id, position, kind, start_utc_ticks, end_utc_ticks)
                VALUES ({tenant}, {company}, {employee}, {id}, 0, 'Travel', {start.Ticks}, {start.Ticks + 1});
            """, ct);
        await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_time_tracking_owner", ct);
        await db.Database.MigrateAsync("20261222210223_CorrectionWithdrawal", ct);
        Assert.Equal(7, (await db.Database.GetAppliedMigrationsAsync(ct)).Count());
        // This older lifecycle probe deliberately stops at the metadata
        // foundation; the dedicated bridge test exercises the later paired
        // owner migrations and their distinct prerequisites.
        await db.Database.MigrateAsync("20261223150156_PeriodTransferMetadataPins", ct);
        await db.Database.MigrateAsync("20261223150156_PeriodTransferMetadataPins", ct);
        await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        var reader = new Access(new(tenant, Guid.NewGuid(), Guid.NewGuid(), false,
            new HashSet<string> { "timetracking.self.read" }, [new(company, "Testbetrieb")]), employee);
        var legacy = await new OwnTimesheets(db, reader, reader).Read(tenant, company, id, ct);
        Assert.Equal(start, legacy.Start);
        Assert.Equal(start.AddTicks(1), legacy.End);
        Assert.Equal("1", legacy.TotalsTicks.Travel);
        await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
    }

    private sealed record Access(ModuleActor Actor, Guid? Employee) : ITenantGate, IOwnTimeEmployee
    {
        public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
            tenantId == Actor.TenantId ? action(Actor) : throw ModuleException.Missing();

        public Task<Guid?> Resolve(Guid tenant, Guid company, CancellationToken ct) => Task.FromResult(Employee);
    }

    private sealed class CheckedAssignment(Func<Task<Guid?>> resolve) : IOwnTimeEmployee
    {
        public Task<Guid?> Resolve(Guid tenant, Guid company, CancellationToken ct) => resolve();
    }

    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        var tenant = Guid.NewGuid();
        var company = Guid.NewGuid();
        var otherCompany = Guid.NewGuid();
        var access = new Access(new(tenant, Guid.NewGuid(), Guid.NewGuid(), false,
            new HashSet<string> { "timetracking.self.read", "timetracking.self.write" },
            [new(company, "Werk A"), new(otherCompany, "Werk B")]), Guid.NewGuid());
        var options = TimeTrackingDbContext.Configure(connectionString);

        async Task<TimeTrackingDbContext> Runtime()
        {
            var db = new TimeTrackingDbContext(options);
            await db.Database.OpenConnectionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            return db;
        }

        static RecordOwnTime Work(DateTime start, DateTime end)
        {
            var from = start.ToString("O", CultureInfo.InvariantCulture);
            var to = end.ToString("O", CultureInfo.InvariantCulture);
            return new(Guid.NewGuid(), from, to, [new("Work", from, to)]);
        }

        async Task<RecordingResult> Record(RecordOwnTime request)
        {
            await using var db = await Runtime();
            return await new OwnTimesheets(db, access, access).Record(tenant, company, request, ct);
        }

        var start = new DateTime(2031, 4, 17, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddHours(1);
        var input = Work(start, end);
        var parallel = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Record(input)));
        var id = Assert.Single(parallel, r => r.Created).Sheet.Id;
        Assert.All(parallel, r => Assert.Equal(id, r.Sheet.Id));
        Assert.NotEqual(input.RequestId, id);

        async Task<bool> TryRecord(RecordOwnTime request)
        {
            try { return (await Record(request)).Created; }
            catch (ModuleException e) when (e.Failure == Failure.Conflict) { return false; }
        }

        Assert.False(await TryRecord(Work(end, end.AddTicks(1)) with { RequestId = input.RequestId }));
        Assert.False(await TryRecord(Work(end.AddTicks(-1), end.AddMinutes(10))));
        Assert.True(await TryRecord(Work(end, end.AddTicks(1))));
        Assert.True(await TryRecord(Work(start.AddTicks(-1), start)));

        var overlap = await Task.WhenAll(TryRecord(Work(end.AddHours(1), end.AddHours(3))),
            TryRecord(Work(end.AddHours(2), end.AddHours(4))));
        Assert.Single(overlap, created => created);

        await using var runtime = await Runtime();
        var service = new OwnTimesheets(runtime, access, access);
        Assert.True(await runtime.Database.SqlQueryRaw<bool>(
            "SELECT time_tracking.own_grants_ok() AND time_tracking.allocation_grants_ok() AND time_tracking.correction_grants_ok() AND time_tracking.correction_withdrawal_grants_ok() AND time_tracking.period_grants_ok() AND time_tracking.withdrawal_grants_ok() AS \"Value\"").SingleAsync(ct));
        var confirmed = await service.Read(tenant, company, id, ct);
        Assert.True(await runtime.Database.SqlQueryRaw<bool>(
            "SELECT time_tracking.warning_grants_ok() AS \"Value\"").SingleAsync(ct));
        Assert.Equal(start, confirmed.Start);
        Assert.Equal(end, confirmed.End);
        Assert.Equal(4, (await service.List(tenant, company, null, ct)).Items.Length);
        Assert.Empty(await runtime.Set<Timesheet>().AsNoTracking().ToArrayAsync(ct));
        Assert.Empty(await runtime.Set<TimeEntry>().AsNoTracking().ToArrayAsync(ct));

        // A regular HR change takes this exclusive lock, on a separate connection.
        // A repeat must resolve the assignment afresh while holding the matching shared lock.
        async Task<bool> CanChangeAssignment()
        {
            await using var directory = await Runtime();
            var key = $"{tenant:N}/{company:N}";
            return await directory.Database.SqlQuery<bool>($"""
                SELECT pg_try_advisory_xact_lock(hashtext('craftos.personnel'), hashtext({key})) AS "Value"
                """).SingleAsync(ct);
        }
        var resolved = false;
        var assignment = new CheckedAssignment(async () =>
        {
            Assert.False(await CanChangeAssignment());
            resolved = true;
            return access.Employee;
        });
        var repeat = await new OwnTimesheets(runtime, access, assignment).Record(tenant, company, input, ct);
        Assert.True(resolved);
        Assert.False(repeat.Created);
        Assert.True(await CanChangeAssignment());
        var removed = new OwnTimesheets(runtime, access, access with { Employee = null });
        Assert.Equal(Failure.Forbidden, (await Assert.ThrowsAsync<ModuleException>(
            () => removed.Record(tenant, company, input, ct))).Failure);
        var reader = access with { Actor = new(tenant, access.Actor.UserId, access.Actor.MembershipId, false,
            new HashSet<string> { "timetracking.self.read" }, access.Actor.Companies) };
        var readOnly = new OwnTimesheets(runtime, reader, reader);
        Assert.False((await readOnly.List(tenant, company, null, ct)).CanRecord);
        Assert.Equal(Failure.Forbidden, (await Assert.ThrowsAsync<ModuleException>(
            () => readOnly.Record(tenant, company, input, ct))).Failure);

        var changed = access with { Employee = Guid.NewGuid() };
        var next = new OwnTimesheets(runtime, changed, changed);
        Assert.Equal(Failure.NotFound, (await Assert.ThrowsAsync<ModuleException>(
            () => next.Read(tenant, company, id, ct))).Failure);
        Assert.True((await next.Record(tenant, company, input, ct)).Created);
        Assert.True((await service.Record(tenant, otherCompany, input, ct)).Created);
        Assert.Equal(Failure.NotFound, (await Assert.ThrowsAsync<ModuleException>(
            () => service.Read(tenant, otherCompany, id, ct))).Failure);
        Assert.Equal(Failure.NotFound, (await Assert.ThrowsAsync<ModuleException>(
            () => service.Record(tenant, Guid.NewGuid(), input, ct))).Failure);
        var owner = new Access(new(tenant, Guid.NewGuid(), Guid.NewGuid(), true, new HashSet<string>(),
            [new(company, "Werk A")]), null);
        var unassigned = new OwnTimesheets(runtime, owner, owner);
        Assert.Equal(Failure.Forbidden, (await Assert.ThrowsAsync<ModuleException>(
            () => unassigned.Record(tenant, company, input, ct))).Failure);
        Assert.Equal(Failure.Forbidden, (await Assert.ThrowsAsync<ModuleException>(
            () => unassigned.Read(tenant, company, id, ct))).Failure);

        for (var day = 1; day <= 17; day++)
            await service.Record(tenant, company, Work(start.AddDays(day), end.AddDays(day)), ct);
        var page = await service.List(tenant, company, null, ct);
        Assert.True(page.CanRecord);
        Assert.Equal(20, page.Items.Length);
        Assert.Equal(page.Items[^1].Id, page.Next);
        var last = await service.List(tenant, company, page.Next, ct);
        Assert.Null(last.Next);
        Assert.Equal(start.AddTicks(-1), Assert.Single(last.Items).Start);

        var gap = Work(start.AddDays(18), end.AddDays(18));
        var partial = await Record(gap with
        {
            Intervals = [new("Travel", gap.Start, "2031-05-05T00:10:00Z"),
                new("Break", "2031-05-05T00:50:00Z", gap.End)]
        });
        Assert.Equal("0", partial.Sheet.TotalsTicks.Work);
        Assert.False(await TryRecord(Work(start.AddDays(18).AddMinutes(15), start.AddDays(18).AddMinutes(30))));
    }
}
