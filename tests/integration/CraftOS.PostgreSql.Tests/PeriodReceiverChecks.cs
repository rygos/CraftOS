using System.Text.Json;
using CraftOS.Context;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Payroll;
using CraftOS.Payroll.Contracts.V1;
using CraftOS.Projects;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static class PeriodReceiverChecks
{
    // One new database per test. The host suite checks real credentials and HR/CRM access.
    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var setup = new NpgsqlCommand("""
            CREATE ROLE craftos_host_runtime NOLOGIN;
            CREATE ROLE craftos_payroll_owner NOLOGIN;
            CREATE ROLE craftos_projects_owner NOLOGIN;
            CREATE SCHEMA payroll AUTHORIZATION craftos_payroll_owner;
            CREATE SCHEMA projects AUTHORIZATION craftos_projects_owner;
            GRANT USAGE ON SCHEMA payroll, projects TO craftos_host_runtime;
            SET ROLE craftos_payroll_owner;
            """, connection);
        await setup.ExecuteNonQueryAsync(ct);
        var pay = new DbContextOptionsBuilder<PayrollDbContext>();
        PayrollDbContext.Configure(pay, connection);
        await using var payroll = new PayrollDbContext(pay.Options);
        Assert.False(payroll.Database.HasPendingModelChanges());
        await payroll.Database.MigrateAsync(ct);
        await payroll.Database.MigrateAsync(ct);

        await payroll.Database.ExecuteSqlRawAsync("RESET ROLE; SET ROLE craftos_projects_owner", ct);
        var opts = new DbContextOptionsBuilder<ProjectsDbContext>();
        ProjectsDbContext.Configure(opts, connection);
        await using var projects = new ProjectsDbContext(opts.Options);
        Assert.False(projects.Database.HasPendingModelChanges());
        await projects.Database.MigrateAsync("20261217213836_ProjectInspections", ct);
        await projects.Database.MigrateAsync(ct);
        await projects.Database.MigrateAsync(ct);
        await projects.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        var fixture = new Fixture(connectionString);
        await fixture.Exercise(projects, ct);
    }

    private sealed class Fixture(string connectionString)
        : ITenantGate, IPayrollPeriodScope, IProjectPeriodScope, IActiveProjectSites
    {
        private readonly Guid tenant = Guid.NewGuid(), company = Guid.NewGuid(), branch = Guid.NewGuid();
        private readonly Guid actor = Guid.NewGuid(), member = Guid.NewGuid(), employee = Guid.NewGuid();
        private readonly Guid project = Guid.NewGuid(), order = Guid.NewGuid(), task = Guid.NewGuid();
        private readonly Guid customer = Guid.NewGuid(), site = Guid.NewGuid(), package = Guid.NewGuid();
        private readonly HashSet<string> rights = ["payroll.periods.receive", "projects.periods.receive", "projects.time.read"];
        private bool siteActive = true;
        private bool sameBranch = true;

        public Task CheckSession(CancellationToken ct) => Task.CompletedTask;

        public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
            action(new(tenant, actor, member, false, rights, [new(company, "Prüfbetrieb")]));

        public Task<bool> CanReceive(Guid tenantId, Guid companyId, Guid workplace, Guid person, CancellationToken ct) =>
            Task.FromResult(sameBranch && (tenantId, companyId, workplace, person) == (tenant, company, branch, employee));

        public bool Take(Guid tenantId, Guid companyId, Guid workplace, Guid user, Guid period) =>
            sameBranch && period != Guid.Empty && (tenantId, companyId, workplace, user) == (tenant, company, branch, actor);

        public Task<T> WithSites<T>(Guid tenantId, Guid companyId,
            Func<CustomerScope, Func<Guid, Guid[], Task>, Task<T>> action, CancellationToken ct)
        {
            var activity = JsonSerializer.Deserialize<ActivityRights>("{}")! with
                { ReadProjectTime = true, ReadProjects = true, ReadOrders = true };
            return action(new(tenant, actor, member, new(false, false, false, false, false,
                new(true, false, false, false), activity), [new(company, "Prüfbetrieb")], false), (id, ids) =>
            {
                if (!siteActive || id != customer || ids.Length != 1 || ids[0] != site) throw ModuleException.Missing();
                return Task.CompletedTask;
            });
        }

        private async Task<PayrollReceipt> Pay(PayrollPeriod input, CancellationToken ct,
            Guid? otherTenant = null, Guid? otherCompany = null)
        {
            var options = new DbContextOptionsBuilder<PayrollDbContext>();
            PayrollDbContext.Configure(options, connectionString);
            await using var db = new PayrollDbContext(options.Options);
            await db.Database.OpenConnectionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            return await new PayrollPeriods(db, this, this)
                .Receive(otherTenant ?? tenant, otherCompany ?? company, branch, input, ct);
        }

        private async Task<ProjectPeriodReceipt> Deliver(ProjectPeriod input, CancellationToken ct)
        {
            var options = new DbContextOptionsBuilder<ProjectsDbContext>();
            ProjectsDbContext.Configure(options, connectionString);
            await using var db = new ProjectsDbContext(options.Options);
            await db.Database.OpenConnectionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            return await new ProjectPeriods(db, this, this, this)
                .Receive(tenant, company, branch, input, ct);
        }

        private void Seed(ProjectsDbContext db)
        {
            var now = DateTime.UtcNow;
            var lead = new ProjectPerson(actor, "Test");
            var date = new DateOnly(2025, 1, 1);
            db.Add(new RegisteredProject(tenant, project, customer, company, "TEST", "Prüfbetrieb", actor, now));
            void Append(int revision, string kind, WorkEvent value) =>
                db.Add(new ProjectRevision(tenant, project, customer, company, revision, actor, now,
                    kind, JsonSerializer.Serialize(value)));
            Append(1, "order", new(Order: new(order, "P1", "Beispiel", lead)));
            Append(2, "site", new(Site: new(site, "B1", "Halle", 1, [])));
            Append(3, "package", new(Package: new(package, "Montage", order, site, "SHK", lead, date, date, false)));
            var first = new WorkTask(task, Guid.NewGuid(), package, "task", "Montage", lead, date, 1, [], [], false);
            Append(4, "task", new(Task: first));
            Append(5, "task", new(Task: first with { Done = true }));
        }

        private async Task RestrictDuringReplay(ProjectsDbContext db, ProjectPeriod input, CancellationToken ct)
        {
            var key = $"{tenant:N}/{project:N}";
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtext('craftos.project_plan'), hashtext({key}))", ct);
            // An unbounded wait here can tie up a mobile reader of the same plan.
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                limit.CancelAfter(TimeSpan.FromSeconds(6));
                var error = await Assert.ThrowsAsync<PostgresException>(() => Deliver(input, limit.Token));
                Assert.Equal(PostgresErrorCodes.LockNotAvailable, error.SqlState);
            }
            var queued = Deliver(input, ct);
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                while (!await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS (SELECT 1 FROM pg_locks WHERE locktype = 'advisory' AND NOT granted
                      AND classid = hashtext('craftos.project_plan')::oid AND objid = hashtext({key})::oid) AS "Value"
                    """).SingleAsync(timeout.Token))
                    await Task.Delay(20, timeout.Token);

                var hidden = new AssignedSite(site, "B1", "Halle", 1,
                    [new ProjectMember(new(Guid.NewGuid(), "Andere Person"), Guid.NewGuid())]);
                db.Add(new ProjectRevision(tenant, project, customer, company, 6, actor, DateTime.UtcNow, "site",
                    JsonSerializer.Serialize(new WorkEvent(Site: hidden))));
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch
            {
                await tx.RollbackAsync(CancellationToken.None);
                try { await queued; } catch (ModuleException) { }
                throw;
            }
            await Refused(Failure.NotFound, () => queued);
        }

        private static async Task Refused(Failure expected, Func<Task> action) =>
            Assert.Equal(expected, (await Assert.ThrowsAsync<ModuleException>(action)).Failure);

        internal async Task Exercise(ProjectsDbContext db, CancellationToken ct)
        {
            Seed(db);
            await db.SaveChangesAsync(ct);
            var id = Guid.NewGuid();
            var next = Guid.NewGuid();
            const long minute = TimeSpan.TicksPerMinute;
            var pay = new PayrollPeriod(id, id, "2025-01", 1, null, employee, 120 * minute, 15 * minute,
                15 * minute, 5 * minute);
            var second = new PayrollPeriod(next, id, pay.Month, 3, id, employee, 0, 0, 0, 0);
            var line = new ProjectPeriodLine(Guid.NewGuid(), project, 4, order, task, true, 45 * minute);
            var input = new ProjectPeriod(id, id, pay.Month, 1, null, [line,
                line with { AllocationId = Guid.NewGuid(), Billable = false, Ticks = 30 * minute }]);
            var empty = new ProjectPeriod(next, id, pay.Month, 3, id, []);
            await Refused(Failure.Conflict, () => Pay(second, ct));
            await Refused(Failure.Conflict, () => Deliver(empty, ct));
            await Refused(Failure.NotFound, () => Deliver(input with { Lines = [line with { ProjectRevision = 3 }] }, ct));
            await Refused(Failure.NotFound, () => Deliver(input with { Lines = [line with { ProjectRevision = 5 }] }, ct));

            // Eight separate sessions per target. The order of acknowledgement is immaterial.
            var payments = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Pay(pay, ct)));
            var receipts = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Deliver(input, ct)));
            Assert.Single(payments.Distinct());
            Assert.Single(receipts.Distinct());
            Assert.NotEqual(payments[0].Id, receipts[0].Id);
            Assert.True(payments[0].Current && receipts[0].Current);

            await Refused(Failure.Conflict, () => Pay(pay with { Work = 1 }, ct));
            await Refused(Failure.Forbidden, () => Pay(pay with { EmployeeId = Guid.NewGuid() }, ct));
            await Refused(Failure.Forbidden, () => Pay(second with { EmployeeId = Guid.NewGuid() }, ct));
            await Refused(Failure.Conflict, () => Pay(second with { Month = "2025-02" }, ct));
            await Refused(Failure.Conflict, () => Deliver(empty with { Month = "2025-02" }, ct));
            await Refused(Failure.Conflict, () => Deliver(input with { Lines = [line] }, ct));
            await Refused(Failure.Forbidden, () => Pay(pay, ct, otherTenant: Guid.NewGuid()));
            await Refused(Failure.Forbidden, () => Pay(pay, ct, otherCompany: Guid.NewGuid()));
            sameBranch = false;
            await Refused(Failure.Forbidden, () => Pay(pay, ct));
            await Refused(Failure.Forbidden, () => Deliver(input, ct));
            sameBranch = true;
            siteActive = false;
            await Refused(Failure.NotFound, () => Deliver(input, ct));
            Assert.Equal(payments[0], await Pay(pay, ct));
            siteActive = true;
            rights.Remove("payroll.periods.receive");
            await Refused(Failure.Forbidden, () => Pay(pay, ct));
            Assert.Equal(receipts[0], await Deliver(input, ct));
            rights.Add("payroll.periods.receive");
            rights.Remove("projects.periods.receive");
            await Refused(Failure.Forbidden, () => Deliver(input, ct));
            rights.Add("projects.periods.receive");

            // Failure between position and payload must not advance the receiving stream.
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE payroll.period_receipt ADD CONSTRAINT test_interruption CHECK (work > 0)
                """, ct);
            await Assert.ThrowsAsync<DbUpdateException>(() => Pay(second, ct));
            Assert.Equal(payments[0], await Pay(pay, ct));
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE payroll.period_receipt DROP CONSTRAINT test_interruption", ct);

            Assert.True((await Pay(second, ct)).Current);
            Assert.True((await Deliver(empty, ct)).Current);
            Assert.Equal(payments[0] with { Current = false }, await Pay(pay, ct));
            Assert.Equal(receipts[0] with { Current = false }, await Deliver(input, ct));
            Assert.Equal(5, await db.Set<ProjectRevision>().CountAsync(ct));
            Assert.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT (SELECT count(*) FROM payroll.period_receipt) = 2 AND
                       (SELECT count(*) FROM projects.period_receipt) = 2 AND
                       (SELECT count(*) FROM projects.inbox_position) = 2 AND
                       (SELECT count(*) FROM payroll.inbox_position) = 2 AND
                       (SELECT sum(work) FROM payroll.period_receipt r JOIN payroll.inbox_position p
                           ON (p.tenant_id,p.company_id,p.message_id) = (r.tenant_id,r.company_id,r.period_id)
                           WHERE NOT EXISTS (SELECT 1 FROM payroll.inbox_position n
                               WHERE (n.tenant_id,n.company_id,n.previous_id) = (p.tenant_id,p.company_id,p.message_id))) = 0 AND
                       (SELECT jsonb_array_length(lines) FROM projects.period_receipt r JOIN projects.inbox_position p
                           ON (p.tenant_id,p.company_id,p.message_id) = (r.tenant_id,r.company_id,r.period_id)
                           WHERE p.version = 3) = 0 AS "Value"
                """).SingleAsync(ct));

            await RestrictDuringReplay(db, input, ct);
            await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            Assert.True(await db.Database.SqlQueryRaw<bool>("""
                SELECT payroll.period_receipt_grants_ok() AND projects.period_receipt_grants_ok() AND
                    NOT EXISTS (SELECT period_id FROM payroll.period_receipt) AND
                    NOT EXISTS (SELECT period_id FROM projects.period_receipt) AS "Value"
                """).SingleAsync(ct));
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlAsync($"""
                SELECT set_config('craftos.tenant_id', {tenant.ToString()}, true),
                    set_config('craftos.company_id', {company.ToString()}, true),
                    set_config('craftos.branch_id', {branch.ToString()}, true),
                    set_config('craftos.actor_id', {actor.ToString()}, true),
                    set_config('craftos.membership_id', {member.ToString()}, true),
                    set_config('craftos.message_id', {id.ToString()}, true),
                    set_config('craftos.series_id', {id.ToString()}, true),
                    set_config('craftos.operation', 'payroll.period_receive', true)
                """, ct);
            Assert.Single(await db.Database.SqlQueryRaw<Guid>("SELECT period_id AS \"Value\" FROM payroll.period_receipt")
                .ToArrayAsync(ct));
            Assert.Empty(await db.Database.SqlQueryRaw<Guid>("SELECT period_id AS \"Value\" FROM projects.period_receipt")
                .ToArrayAsync(ct));
            await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.branch_id', {Guid.NewGuid().ToString()}, true)", ct);
            Assert.Empty(await db.Database.SqlQueryRaw<Guid>("SELECT period_id AS \"Value\" FROM payroll.period_receipt")
                .ToArrayAsync(ct));
            await tx.RollbackAsync(ct);
        }
    }
}
