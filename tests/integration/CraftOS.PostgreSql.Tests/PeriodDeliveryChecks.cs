using System.Text.Json;
using CraftOS.Context;
using CraftOS.Payroll;
using CraftOS.Payroll.Contracts.V1;
using CraftOS.Postgres;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static class PeriodDeliveryChecks
{
    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        var options = new DbContextOptionsBuilder<TimeTrackingDbContext>();
        TimeTrackingDbContext.Configure(options, connection);
        await using var db = new TimeTrackingDbContext(options.Options);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE ROLE craftos_host_runtime NOLOGIN NOINHERIT;
            CREATE ROLE craftos_time_tracking_owner NOLOGIN NOINHERIT;
            CREATE ROLE craftos_payroll_owner NOLOGIN NOINHERIT;
            CREATE SCHEMA time_tracking AUTHORIZATION craftos_time_tracking_owner;
            CREATE SCHEMA payroll AUTHORIZATION craftos_payroll_owner;
            ALTER DEFAULT PRIVILEGES FOR ROLE craftos_time_tracking_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
            ALTER DEFAULT PRIVILEGES FOR ROLE craftos_payroll_owner REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
            GRANT USAGE ON SCHEMA time_tracking, payroll TO craftos_host_runtime;
            SET ROLE craftos_payroll_owner;
            """, ct);
        var pay = new DbContextOptionsBuilder<PayrollDbContext>();
        PayrollDbContext.Configure(pay, connection);
        await using var payroll = new PayrollDbContext(pay.Options);
        await payroll.Database.MigrateAsync(ct);
        await db.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_time_tracking_owner", ct);
        await db.Database.MigrateAsync("20261222210223_CorrectionWithdrawal", ct);
        await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        var fixture = new Fixture(connectionString);
        await fixture.Exercise(db, payroll, ct);
    }

    internal static async Task VerifyBackfillAsync(string connectionString, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        var options = new DbContextOptionsBuilder<TimeTrackingDbContext>();
        TimeTrackingDbContext.Configure(options, connection);
        await using var db = new TimeTrackingDbContext(options.Options);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE ROLE craftos_host_runtime NOLOGIN;
            CREATE ROLE craftos_time_tracking_owner NOLOGIN;
            CREATE SCHEMA time_tracking AUTHORIZATION craftos_time_tracking_owner;
            GRANT USAGE ON SCHEMA time_tracking TO craftos_host_runtime;
            SET ROLE craftos_time_tracking_owner;
            """, ct);
        await db.Database.MigrateAsync("20261223123740_MobileAttendanceReceipts", ct);
        await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        await new Fixture(connectionString).Backfill(db, ct);
    }

    private sealed class Fixture(string connectionString)
        : ITenantGate, IPeriodDeliveryScope, IPayrollPeriodScope, IPeriodRecipients
    {
        private readonly Guid tenant = Guid.NewGuid(), company = Guid.NewGuid(), branch = Guid.NewGuid();
        private readonly Guid actor = Guid.NewGuid(), member = Guid.NewGuid(), reviewer = Guid.NewGuid();
        private readonly Guid user = Guid.NewGuid(), applicant = Guid.NewGuid(), employee = Guid.NewGuid();
        private readonly Guid project = Guid.NewGuid(), order = Guid.NewGuid(), task = Guid.NewGuid();
        private readonly HashSet<string> rights = ["payroll.periods.receive", "projects.periods.receive",
            "projects.time.read", "projects.directory.read", "projects.orders.read", "crm.customers.read",
            "crm.properties.read"];
        private readonly DateTime submitted = new(2025, 6, 1, 8, 0, 0, DateTimeKind.Utc);
        private bool access = true, loseReply = true;
        private bool denyAfterReceipt, sessionValid = true;
        private int invalidProjections;
        private Guid? busy;
        private int waits, projectWrites;
        private bool revokeOnWait;
        private readonly HashSet<Guid> hidden = [];
        public void ReportInvalidProjection() => invalidProjections++;

        public Task CheckSession(CancellationToken ct)
        {
            if (!sessionValid) throw ModuleException.Forbidden();
            return Task.CompletedTask;
        }

        public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
            action(new(tenant, actor, member, false, rights, [new(company, "Prüfbetrieb")]));

        public Task<bool> CanReceive(Guid tenantId, Guid companyId, Guid workplace, Guid person, CancellationToken ct) =>
            Task.FromResult(access && (tenantId, companyId, workplace, person) == (tenant, company, branch, employee));

        public Task<Guid?> Branch(Guid tenantId, Guid companyId, CancellationToken ct) => Task.FromResult<Guid?>(branch);

        public Task<bool> Matches(Guid tenantId, Guid companyId, Guid workplace, Guid person, Guid account,
            Guid membership, Guid? projectPeriod, CancellationToken ct) =>
            Task.FromResult(access && projectPeriod != Guid.Empty && (tenantId, companyId, workplace, person, account, membership) ==
                (tenant, company, branch, employee, user, applicant));

        public async Task<InternalReceipt> Payroll(Guid tenantId, Guid companyId, Guid workplace,
            ReleasedPayroll input, CancellationToken ct)
        {
            var options = new DbContextOptionsBuilder<PayrollDbContext>();
            PayrollDbContext.Configure(options, connectionString);
            await using var db = new PayrollDbContext(options.Options);
            await db.Database.OpenConnectionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            var r = input.Reference;
            var receipt = await new PayrollPeriods(db, this, this).Receive(tenantId, companyId, workplace,
                new(r.Id, r.SeriesId, r.Month, r.Version, r.PreviousId, input.EmployeeId,
                    input.Work, input.Travel, input.Break, input.Gaps), ct);
            if (loseReply)
            {
                loseReply = false;
                throw new IOException("Synthetic interruption after receiver commit");
            }
            if (denyAfterReceipt) sessionValid = false;
            return new(receipt.Id, receipt.PeriodId, receipt.ReceivedAt);
        }

        public Task<bool> ProjectsVisible(Guid tenantId, Guid companyId, Guid workplace, ReleasedProjects input,
            CancellationToken ct)
        {
            if (busy == input.Reference.Id && waits++ == 0)
            {
                if (revokeOnWait) rights.Remove("projects.periods.receive");
                throw new PostgresException("Synthetic wait", "ERROR", "ERROR", PostgresErrorCodes.LockNotAvailable);
            }
            return Task.FromResult(!hidden.Contains(input.Reference.Id));
        }

        public Task<InternalReceipt> Projects(Guid tenantId, Guid companyId, Guid workplace,
            ReleasedProjects input, CancellationToken ct)
        {
            var line = Assert.Single(input.Lines);
            Assert.Equal((project, 4L, order, task, true, 1L), (line.ProjectId, line.ProjectRevision,
                line.OrderId, line.TaskId, line.Billable, line.Ticks));
            if (++projectWrites == 1)
                throw new DbUpdateException("Synthetic write wait", new PostgresException(
                    "Synthetic wait", "ERROR", "ERROR", PostgresErrorCodes.LockNotAvailable));
            throw new IOException("Synthetic project outage");
        }

        private (PeriodSubmission Submission, PeriodSource Source) Snapshot(string month, long version,
            Guid? previous, params PeriodShift[] shifts)
        {
            var range = PeriodRange.Closed(month, submitted);
            var frozen = PeriodRules.Snapshot(shifts);
            // The pagination fixture must be ordered even on a sub-millisecond machine.
            var id = Guid.CreateVersion7(new DateTimeOffset(submitted).AddMilliseconds(version));
            return (new(tenant, company, employee, id, branch, user, applicant, Guid.NewGuid(), submitted,
                month, range.Start, range.End, version, previous, "preview", frozen.SourceKey,
                JsonSerializer.Serialize(frozen.Report)), new(tenant, company, id, frozen.Sources));
        }

        private PeriodDecision Decision(Guid id, bool approved) =>
            new(tenant, company, id, reviewer, actor, member, Guid.NewGuid(), submitted.AddSeconds(1), approved);

        private Task Open(TimeTrackingDbContext db, Guid id, string operation, CancellationToken ct) =>
            db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.company_id', {company.ToString()}, true),
                       set_config('craftos.branch_id', {branch.ToString()}, true),
                       set_config('craftos.period_id', {id.ToString()}, true),
                       set_config('craftos.employee_id', {reviewer.ToString()}, true),
                       set_config('craftos.operation', {operation}, true)
                """, ct);

        private Task Approve(TimeTrackingDbContext db, PeriodSubmission p, CancellationToken ct) =>
            db.RunScoped(this, tenant, "time_tracking.period_decide", _ => true, async _ =>
            {
                await Open(db, p.Id, "time_tracking.period_decide", ct);
                var decision = Decision(p.Id, true);
                db.Add(decision);
                PeriodProjectionWriter.Enqueue(db, p, decision);
                return await db.SaveChangesAsync(ct);
            }, ct);

        private static Task<bool> Ready(TimeTrackingDbContext db, CancellationToken ct) =>
            db.Database.SqlQueryRaw<bool>("""
                SELECT to_regclass('time_tracking.period_upgrade') IS NULL
                    AND time_tracking.period_handoff_grants_ok() AND time_tracking.period_grants_ok()
                    AND time_tracking.period_transfer_metadata_grants_ok()
                    AND time_tracking.allocation_grants_ok() AND time_tracking.withdrawal_grants_ok() AS "Value"
                """).SingleAsync(ct);

        private static async Task Refused(Failure expected, Func<Task> action) =>
            Assert.Equal(expected, (await Assert.ThrowsAsync<ModuleException>(action)).Failure);

        internal async Task Exercise(TimeTrackingDbContext db, PayrollDbContext payroll, CancellationToken ct)
        {
            var january = PeriodRange.Closed("2025-01", submitted);
            var start = new DateTimeOffset(january.End - 1, TimeSpan.Zero);
            var end = start.AddTicks(2);
            var key = new TimesheetKey(tenant, company, employee, Guid.NewGuid());
            var shift = new RecordedShift(key, start, end, [new(TimeKind.Work, start, end)]);
            await db.AppendAsync(shift, ct);
            var span = new PeriodAllocation(Guid.NewGuid(), start.UtcTicks, end.UtcTicks);
            db.Add(new Allocation(tenant, company, employee, span.Id, key.Id, Guid.NewGuid(), span.Start, span.End,
                true, Guid.NewGuid(), project, 4, order, Guid.NewGuid(), Guid.NewGuid(), task, user, applicant, submitted));
            var clipped = PeriodRules.Clip(january, new(shift, shift, 0), [span]);
            var (first, source) = Snapshot(january.Month, 1, null, clipped);
            var (rejected, rejection) = Snapshot(january.Month, 2, first.Id);
            var (withdrawn, withdrawal) = Snapshot(january.Month, 3, first.Id);
            var (pending, replacement) = Snapshot(january.Month, 4, first.Id);
            var (stale, invalidated) = Snapshot("2025-04", 1, null);
            // The final eligible source is damaged. Even earlier, valid deliveries must roll back.
            db.AddRange(first, source, Decision(first.Id, true), rejected, rejection, Decision(rejected.Id, false),
                withdrawn, withdrawal, new PeriodWithdrawal(tenant, company, withdrawn.Id, user, Guid.NewGuid(), submitted),
                pending, replacement with { Sources = "{}" }, stale, invalidated, new PeriodConflict(tenant, company, stale.Id));
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_time_tracking_owner", ct);
            await db.Database.MigrateAsync("20261223150156_PeriodTransferMetadataPins", ct);
            Assert.False(await Ready(db, ct));
            await Assert.ThrowsAsync<InvalidOperationException>(() => PeriodProjectionUpgrade.Complete(db, ct));
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            Assert.Empty(await db.Set<PeriodDelivery>().ToListAsync(ct));
            Assert.Empty(await db.Set<PeriodProjection>().ToListAsync(ct));
            Assert.Empty(await db.Set<PeriodTransferSealPin>().ToListAsync(ct));
            Assert.Empty(await db.Set<PeriodTransferApprovalPin>().ToListAsync(ct));
            Assert.True(await db.Database.SqlQueryRaw<bool>("SELECT time_tracking.period_grants_ok() AS \"Value\"")
                .SingleAsync(ct));
            await db.Database.ExecuteSqlAsync($"""
                UPDATE time_tracking.period_source SET sources = {replacement.Sources}::jsonb WHERE period_id = {pending.Id}
                """, ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_time_tracking_owner", ct);
            await PeriodProjectionUpgrade.Complete(db, ct);
            await PeriodProjectionUpgrade.Complete(db, ct);
            Assert.True(await Ready(db, ct));
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            Assert.Equal(4, await db.Set<PeriodProjection>().CountAsync(ct));
            Assert.Equal(2, await db.Set<PeriodDelivery>().CountAsync(ct));
            Assert.Equal(4, await db.Set<PeriodTransferSealPin>().CountAsync(ct));
            Assert.Equal(2, await db.Set<PeriodTransferApprovalPin>().CountAsync(ct));
            Assert.Empty(await db.Set<PeriodTransferReceiptPin>().ToListAsync(ct));
            await CheckMetadataBoundary(db, ct);
            Assert.All(await db.Set<PeriodDelivery>().ToListAsync(ct), d => Assert.Equal(first.Id, d.PeriodId));
            await CheckScope(db, first, pending, ct);
            await ExerciseDelivery(db, payroll, first, pending, ct);
            await CheckPages(db, first.Id, ct);
        }

        internal async Task Backfill(TimeTrackingDbContext db, CancellationToken ct)
        {
            // Old already-deployed schema: both projections and deliveries,
            // only Payroll has acknowledged. Do not use any new pin writer.
            var range = PeriodRange.Closed("2025-01", submitted);
            var start = new DateTimeOffset(range.Start, TimeSpan.Zero);
            var end = start.AddTicks(1);
            var shift = new RecordedShift(new(tenant, company, employee, Guid.NewGuid()), start, end,
                [new(TimeKind.Work, start, end)]);
            await db.AppendAsync(shift, ct);
            var (p, source) = Snapshot(range.Month, 1, null,
                PeriodRules.Clip(range, new(shift, shift, 0), []));
            var decision = Decision(p.Id, true);
            db.AddRange(p, source, decision);
            var projections = await PeriodProjectionWriter.Freeze(db, p, source, p.Id, ct);
            db.AddRange(projections);
            var addresses = projections.Select(a => new PeriodDelivery(tenant, company, p.Id, a.Recipient,
                branch, employee, user, applicant, p.Month, p.Version, p.PreviousId, p.SourceKey)).ToArray();
            db.AddRange(addresses);
            var claim = Guid.NewGuid();
            var receipt = Guid.NewGuid();
            db.Add(new PeriodAttempt(tenant, company, p.Id, PeriodRecipient.Payroll, claim, actor, member,
                submitted.AddSeconds(2), submitted.AddSeconds(32)));
            db.Add(new PeriodAcknowledgement(tenant, company, p.Id, PeriodRecipient.Payroll, claim, receipt,
                submitted.AddSeconds(3), submitted.AddSeconds(4)));
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_time_tracking_owner", ct);
            await db.Database.MigrateAsync("20261223150156_PeriodTransferMetadataPins", ct);
            Assert.True(await Ready(db, ct));
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            Assert.Equal(projections.Select(PeriodTransferMetadataModel.Seal).OrderBy(a => a.Recipient),
                await db.Set<PeriodTransferSealPin>().OrderBy(a => a.Recipient).ToArrayAsync(ct));
            Assert.Equal(addresses.Select(a => PeriodTransferMetadataModel.Approval(a, decision)).OrderBy(a => a.Recipient),
                await db.Set<PeriodTransferApprovalPin>().OrderBy(a => a.Recipient).ToArrayAsync(ct));
            var pin = Assert.Single(await db.Set<PeriodTransferReceiptPin>().ToArrayAsync(ct));
            Assert.Equal((p.Id, PeriodRecipient.Payroll, receipt), (pin.PeriodId, pin.Recipient, pin.ReceiptId));
            await CheckMetadataBoundary(db, ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_time_tracking_owner", ct);
            await Assert.ThrowsAsync<NotSupportedException>(() =>
                db.Database.MigrateAsync("20261223123740_MobileAttendanceReceipts", ct));
            Assert.True(await Ready(db, ct));
        }

        private static async Task CheckMetadataBoundary(TimeTrackingDbContext db, CancellationToken ct)
        {
            // No read, update or owner bypass, even in a synthetically selected
            // operation. A catalog drift is visible to the actual readiness function.
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            foreach (var query in new[] { "SELECT * FROM time_tracking.period_transfer_seal_pin",
                "SELECT * FROM time_tracking.period_transfer_approval_pin", "SELECT * FROM time_tracking.period_transfer_receipt_pin" })
            {
                var denied = await Assert.ThrowsAsync<PostgresException>(() =>
                    db.Database.ExecuteSqlRawAsync(query, ct));
                Assert.Equal("42501", denied.SqlState);
            }
            await db.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_time_tracking_owner", ct);
            Assert.Empty(await db.Set<PeriodTransferSealPin>().AsNoTracking().ToListAsync(ct));
            Assert.Empty(await db.Set<PeriodTransferApprovalPin>().AsNoTracking().ToListAsync(ct));
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            await db.Database.ExecuteSqlRawAsync("""
                GRANT SELECT (payload_key) ON time_tracking.period_transfer_seal_pin TO craftos_host_runtime
                """, ct);
            try { Assert.False(await Ready(db, ct)); }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("""
                    REVOKE SELECT (payload_key) ON time_tracking.period_transfer_seal_pin FROM craftos_host_runtime
                    """, ct);
            }
            Assert.True(await Ready(db, ct));
            await db.Database.ExecuteSqlRawAsync("""
                CREATE POLICY unexpected_transfer_read ON time_tracking.period_transfer_seal_pin
                    FOR SELECT TO craftos_host_runtime USING (true)
                """, ct);
            try { Assert.False(await Ready(db, ct)); }
            finally { await db.Database.ExecuteSqlRawAsync("DROP POLICY unexpected_transfer_read ON time_tracking.period_transfer_seal_pin", ct); }
            Assert.True(await Ready(db, ct));
        }

        private async Task CheckPages(TimeTrackingDbContext db, Guid damaged, CancellationToken ct)
        {
            // Cover several hidden batches as well as a non-empty continuation.
            for (var index = 0; index < 42; index++)
            {
                var month = new DateOnly(2020, 1, 1).AddMonths(index)
                    .ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
                var range = PeriodRange.Closed(month, submitted);
                var start = new DateTimeOffset(range.Start, TimeSpan.Zero);
                var end = start.AddTicks(1);
                var shift = new RecordedShift(new(tenant, company, employee, Guid.NewGuid()), start, end,
                    [new(TimeKind.Work, start, end)]);
                await db.AppendAsync(shift, ct);
                var (submission, source) = Snapshot(month, 1, null,
                    PeriodRules.Clip(range, new(shift, shift, 0), []));
                var decision = Decision(submission.Id, true);
                db.AddRange(submission, source, decision);
                var projections = await PeriodProjectionWriter.Freeze(db, submission, source, submission.Id, ct);
                db.AddRange(projections);
                db.AddRange(projections.Select(PeriodTransferMetadataModel.Seal));
                PeriodProjectionWriter.Enqueue(db, submission, decision);
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }
            var ordered = await db.Set<PeriodDelivery>().AsNoTracking()
                .Where(d => d.Recipient == PeriodRecipient.Projects && d.PeriodId != damaged)
                .OrderBy(d => d.PeriodId).Select(d => d.PeriodId).ToArrayAsync(ct);
            hidden.UnionWith(ordered.Take(21));
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            var service = new PeriodDeliveries(db, this, this, this);
            var page = await service.Projects(tenant, company, null, ct);
            Assert.Equal(ordered.Skip(21).Take(20), page.Items.Select(i => i.Id));
            Assert.Equal(page.Items[^1].Id, page.Next);
            var last = await service.Projects(tenant, company, page.Next, ct);
            Assert.Equal(ordered.Skip(41), last.Items.Select(i => i.Id));
            Assert.Null(last.Next);
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        }

        private async Task CheckScope(TimeTrackingDbContext db, PeriodSubmission first, PeriodSubmission pending,
            CancellationToken ct)
        {
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            await Assert.ThrowsAsync<InvalidOperationException>(() => PeriodProjectionUpgrade.Complete(db, ct));
            var forbidden = await Assert.ThrowsAsync<PostgresException>(() =>
                db.Set<PeriodSource>().AsNoTracking().ToListAsync(ct));
            Assert.Equal("42501", forbidden.SqlState);
            var (february, document) = Snapshot("2025-02", 1, null,
                new PeriodShift(Guid.NewGuid(), 0, null, first.EndUtcTicks, first.EndUtcTicks + 1,
                    [new(0, TimeKind.Work, first.EndUtcTicks, first.EndUtcTicks + 1)], []));
            await db.RunScoped(this, tenant, "time_tracking.period_submit", _ => true, async _ =>
            {
                await Open(db, february.Id, "time_tracking.period_submit", ct);
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.actor_id', {user.ToString()}, true),
                           set_config('craftos.membership_id', {applicant.ToString()}, true),
                           set_config('craftos.employee_id', {employee.ToString()}, true)
                    """, ct);
                db.AddRange(february, document);
                await PeriodProjectionWriter.Stage(db, february, document, ct);
                await db.SaveChangesAsync(ct);
                Assert.Empty(await db.Set<PeriodProjection>().AsNoTracking().ToListAsync(ct));
                return true;
            }, ct);

            await db.RunScoped(this, tenant, "time_tracking.period_payroll", _ => true, async _ =>
            {
                await Open(db, first.Id, "time_tracking.period_payroll", ct);
                Assert.Equal(PeriodRecipient.Payroll,
                    Assert.Single(await db.Set<PeriodProjection>().AsNoTracking().ToListAsync(ct)).Recipient);
                Assert.Equal(PeriodRecipient.Payroll,
                    Assert.Single(await db.Set<PeriodDelivery>().AsNoTracking().ToListAsync(ct)).Recipient);
                await Open(db, pending.Id, "time_tracking.period_projects", ct);
                Assert.Empty(await db.Set<PeriodProjection>().AsNoTracking().ToListAsync(ct));
                foreach (var scope in new[] { "craftos.tenant_id", "craftos.company_id", "craftos.branch_id" })
                {
                    await Open(db, first.Id, "time_tracking.period_payroll", ct);
                    await db.Database.ExecuteSqlAsync($"""
                        SELECT set_config('craftos.tenant_id', {tenant.ToString()}, true)
                        """, ct);
                    await db.Database.ExecuteSqlAsync($"SELECT set_config({scope}, {Guid.NewGuid().ToString()}, true)", ct);
                    Assert.Empty(await db.Set<PeriodDelivery>().AsNoTracking().ToListAsync(ct));
                    Assert.Empty(await db.Set<PeriodProjection>().AsNoTracking().ToListAsync(ct));
                }
                return true;
            }, ct);
            // Put a failed second destination in the approval transaction. It cannot leave a
            // decision with only one destination, or advance the preceding active version.
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE time_tracking.period_delivery ADD CONSTRAINT stop_second
                CHECK (recipient <> 'Projects' OR version = 1)
                """, ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            await Assert.ThrowsAsync<DbUpdateException>(() => Approve(db, pending, ct));
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            Assert.False(await db.Set<PeriodDecision>().AnyAsync(d => d.PeriodId == pending.Id, ct));
            Assert.Equal(2, await db.Set<PeriodDelivery>().CountAsync(ct));
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE time_tracking.period_delivery DROP CONSTRAINT stop_second", ct);
        }

        private async Task<DeliveredPeriod?> ParallelReceive(Guid id, CancellationToken ct)
        {
            await using var db = new TimeTrackingDbContext(TimeTrackingDbContext.Configure(connectionString));
            await db.Database.OpenConnectionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            try
            {
                return await new PeriodDeliveries(db, this, this, this).ReceivePayroll(tenant, company, id, new(1), ct);
            }
            catch (ModuleException e) when (e.Failure == Failure.Conflict)
            {
                return null;
            }
        }

        private async Task ExerciseDelivery(TimeTrackingDbContext db, PayrollDbContext payroll,
            PeriodSubmission first, PeriodSubmission pending, CancellationToken ct)
        {
            var service = new PeriodDeliveries(db, this, this, this);
            Task<DeliveredPeriod> Send() => service.ReceivePayroll(tenant, company, first.Id, new(1), ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            await Refused(Failure.NotFound, () => service.ReceivePayroll(tenant, company, pending.Id, new(4), ct));
            await Refused(Failure.Conflict, () => service.ReceivePayroll(tenant, company, first.Id, new(2), ct));
            await Refused(Failure.Forbidden, () => service.Payroll(tenant, Guid.NewGuid(), null, ct));
            await Refused(Failure.Forbidden, () => service.Payroll(Guid.NewGuid(), company, null, ct));
            await Assert.ThrowsAsync<IOException>(() => service.ReceiveProjects(tenant, company, first.Id, new(1), ct));
            Assert.Equal(2, projectWrites);
            await Assert.ThrowsAsync<IOException>(Send);
            await Refused(Failure.Conflict, Send);
            var item = Assert.Single((await service.Payroll(tenant, company, null, ct)).Items);
            Assert.NotNull(item.RetryAfter);
            Assert.Null(item.ReceiptId);
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            var receipt = Assert.Single(await payroll.Set<ReceivedPeriod>().AsNoTracking().ToListAsync(ct));
            Assert.Equal(1, receipt.Work);
            Assert.Empty(await db.Set<PeriodAcknowledgement>().ToListAsync(ct));
            // Only the isolated fixture owner advances the synthetic lease, never the runtime.
            await db.Database.ExecuteSqlRawAsync("""
                UPDATE time_tracking.period_attempt
                   SET claimed_at = claimed_at - interval '1 minute', expires_at = expires_at - interval '1 minute'
                 WHERE recipient = 'Payroll'
                """, ct);
            var stale = await db.Set<PeriodAttempt>().AsNoTracking()
                .SingleAsync(a => a.Recipient == PeriodRecipient.Payroll, ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            var invalid = await Assert.ThrowsAsync<DbUpdateException>(() =>
                db.RunScoped(this, tenant, "time_tracking.period_payroll", _ => true, async _ =>
                {
                    await Open(db, first.Id, "time_tracking.period_payroll", ct);
                    var now = await db.Database.SqlQueryRaw<DateTime>("SELECT clock_timestamp() AS \"Value\"").SingleAsync(ct);
                    db.Add(new PeriodAcknowledgement(tenant, company, first.Id, PeriodRecipient.Payroll,
                        stale.ClaimId, receipt.ReceiptId, receipt.ReceivedAt, now));
                    return await db.SaveChangesAsync(ct);
                }, ct));
            Assert.Equal("42501", Assert.IsType<PostgresException>(invalid.GetBaseException()).SqlState);
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            var replies = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => ParallelReceive(first.Id, ct)));
            var delivered = Assert.Single(replies.OfType<DeliveredPeriod>().Distinct());
            Assert.Equal(receipt.ReceiptId, delivered.ReceiptId);
            Assert.Equal(receipt.ReceivedAt, delivered.ReceivedAt);
            Assert.Equal(2, await db.Set<PeriodAttempt>().CountAsync(a => a.Recipient == PeriodRecipient.Payroll, ct));
            Assert.Single(await db.Set<PeriodAcknowledgement>().ToListAsync(ct));
            var metadataReceipt = Assert.Single(await db.Set<PeriodTransferReceiptPin>().ToListAsync(ct));
            Assert.Equal(delivered.ReceiptId, metadataReceipt.ReceiptId);
            Assert.Single(await payroll.Set<ReceivedPeriod>().ToListAsync(ct));
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            rights.Remove("payroll.periods.receive");
            await Refused(Failure.Forbidden, Send);
            rights.Add("payroll.periods.receive");
            access = false;
            await Refused(Failure.NotFound, Send);
            Assert.Empty((await service.Payroll(tenant, company, null, ct)).Items);
            access = true;
            Assert.Equal(delivered, await Send());
            await Approve(db, pending, ct);
            Assert.Equal(2, (await service.Payroll(tenant, company, null, ct)).Items.Length);
            // A wait on the second row must restart the list, including its cursor and
            // all permissions. No duplicate or skipped item from the aborted first read.
            busy = pending.Id;
            var page = await service.Projects(tenant, company, null, ct);
            Assert.Equal(2, waits);
            Assert.Equal([first.Id, pending.Id], page.Items.Select(i => i.Id));
            waits = 0;
            revokeOnWait = true;
            await Refused(Failure.Forbidden, () => service.Projects(tenant, company, null, ct));
            Assert.Equal(1, waits);
            rights.Add("projects.periods.receive");
            busy = null;
            // A completed independent receipt cannot be falsely acknowledged
            // by a request whose final authorization has been withdrawn.
            denyAfterReceipt = true;
            await Refused(Failure.Forbidden, () => service.ReceivePayroll(tenant, company, pending.Id, new(4), ct));
            denyAfterReceipt = false;
            sessionValid = true;
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            var unconfirmed = await payroll.Set<ReceivedPeriod>().AsNoTracking()
                .SingleAsync(p => p.PeriodId == pending.Id, ct);
            Assert.False(await db.Set<PeriodAcknowledgement>().AnyAsync(a => a.PeriodId == pending.Id, ct));
            await db.Database.ExecuteSqlAsync($"""
                UPDATE time_tracking.period_attempt
                   SET claimed_at = claimed_at - interval '1 minute', expires_at = expires_at - interval '1 minute'
                 WHERE recipient = 'Payroll' AND period_id = {pending.Id}
                """, ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            var latest = await service.ReceivePayroll(tenant, company, pending.Id, new(4), ct);
            Assert.Equal(unconfirmed.ReceiptId, latest.ReceiptId);
            Assert.Equal(unconfirmed.ReceivedAt, latest.ReceivedAt);
            Assert.NotEqual(delivered.ReceiptId, latest.ReceiptId);
            Assert.Equal(delivered, await Send());
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            Assert.Equal(2, await db.Set<PeriodAcknowledgement>().CountAsync(ct));
            Assert.Equal(0, await payroll.Set<ReceivedPeriod>().Where(p => p.PeriodId == pending.Id)
                .Select(p => p.Work).SingleAsync(ct));

            // The new exact metadata FK additionally protects the sealed hash
            // against even this privileged synthetic corruption. Preserve the
            // previous damaged-contract test by corrupting the body instead.
            var changedSeal = await Assert.ThrowsAsync<PostgresException>(() =>
                db.Database.ExecuteSqlAsync($"""
                    UPDATE time_tracking.period_projection SET payload_key = repeat('0', 64)
                     WHERE period_id = {first.Id} AND recipient = 'Projects'
                    """, ct));
            Assert.Equal("23503", changedSeal.SqlState);
            await db.Database.ExecuteSqlAsync($"""
                UPDATE time_tracking.period_projection SET payload = '[]'::jsonb
                 WHERE period_id = {first.Id} AND recipient = 'Projects'
                """, ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            var valid = Assert.Single((await service.Projects(tenant, company, null, ct)).Items);
            Assert.Equal(pending.Id, valid.Id);
            Assert.Null(valid.PreviousId);
            var continued = Assert.Single((await service.Projects(tenant, company, first.Id, ct)).Items);
            Assert.Equal(valid, continued);
            Assert.Equal(2, invalidProjections);
            await Refused(Failure.NotFound, () => service.ReceiveProjects(tenant, company, first.Id, new(1), ct));
            Assert.Equal(3, invalidProjections);
            Assert.Equal(delivered, await Send());
            Assert.Equal(2, (await service.Payroll(tenant, company, null, ct)).Items.Length);
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
            Assert.Equal(1, await db.Set<PeriodAttempt>().CountAsync(a => a.Recipient == PeriodRecipient.Projects, ct));
        }
    }
}
