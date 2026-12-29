using CraftOS.Context;
using CraftOS.HumanResources;
using CraftOS.HumanResources.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

// Private synthetic PostgreSQL fixture. The existing EmployeeDirectory
// performs real Register/Revise; only organization/member ports are fixtures.
// This is not a trusted vote reader or a production recovery procedure.
internal static class TransferWorkplaceHeadChecks
{
    private sealed record Gate(ModuleActor Actor) : ITenantGate
    {
        public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
            tenantId == Actor.TenantId ? action(Actor) : throw ModuleException.Missing();
    }

    private sealed record Organization(Guid Old, Guid New, Guid Team, Guid Member) : IWorkplaceDirectory
    {
        public Task<Workplace> Read(Guid tenant, Guid company, bool includeAccounts, CancellationToken ct) =>
            Task.FromResult(new Workplace([new(Old, "A", "A"), new(New, "B", "B")],
                [new(Team, "Team", New)], includeAccounts ? [new(Member, "Test")] : []));
    }

    private static async Task<int> Execute(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<T> Scalar<T>(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return Assert.IsType<T>(await command.ExecuteScalarAsync(ct));
    }

    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        await using var owner = new NpgsqlConnection(connectionString);
        await owner.OpenAsync(ct);
        await Execute(owner, """
            CREATE ROLE craftos_host_runtime NOLOGIN;
            CREATE ROLE craftos_personnel_owner NOLOGIN;
            CREATE ROLE qa_transfer_workplace_other NOLOGIN;
            CREATE SCHEMA personnel AUTHORIZATION craftos_personnel_owner;
            GRANT USAGE ON SCHEMA personnel TO craftos_host_runtime;
            SET ROLE craftos_personnel_owner;
            """, ct);
        var options = new DbContextOptionsBuilder<HumanResourcesDbContext>();
        HumanResourcesDbContext.Configure(options, owner);
        await using var hr = new HumanResourcesDbContext(options.Options);
        await hr.Database.MigrateAsync("20261223062841_WarningRules", ct);
        var tenant = Guid.NewGuid(); var company = Guid.NewGuid();
        var actor = new ModuleActor(tenant, Guid.NewGuid(), Guid.NewGuid(), false,
            new HashSet<string> { "personnel.staff.read", "personnel.staff.edit", "personnel.accounts.assign" },
            [new(company, "Testbetrieb")]);
        var old = Guid.NewGuid(); var next = Guid.NewGuid(); var team = Guid.NewGuid(); var member = Guid.NewGuid();
        var directory = new EmployeeDirectory(hr, new Gate(actor), new Organization(old, next, team, member));
        EmployeeDetails Details(Guid? branch, Guid? teamId, bool active, Guid? link, bool change = false) =>
            new("Synthetisch", "Montage", branch, teamId, active, link, change);
        await Execute(owner, "SET ROLE craftos_host_runtime", ct);
        var person = await directory.Register(tenant, company,
            new("TRANSFER-ONE", Details(old, null, true, member, true)), ct);
        person = await directory.Revise(tenant, company, person.Id,
            new(person.Revision, Details(next, team, true, null)), ct);
        Assert.Equal(2L, person.Revision);
        await Execute(owner, "RESET ROLE; SET ROLE craftos_personnel_owner", ct);

        // A preexisting altered source must not become the trusted baseline.
        await Execute(owner, "ALTER POLICY authorized_read ON personnel.employee_revision USING (true)", ct);
        await Assert.ThrowsAsync<PostgresException>(() => hr.Database.MigrateAsync(ct));
        Assert.True(await Scalar<bool>(owner, "SELECT to_regclass('personnel.transfer_workplace_head') IS NULL", ct));
        await Execute(owner, """
            ALTER POLICY authorized_read ON personnel.employee_revision
                USING (current_setting('craftos.operation', true) IN ('personnel.read','personnel.edit'))
            """, ct);
        // PostgreSQL 18 aclitem[] inputs with zero dimensions must not be
        // passed directly to aclexplode. Both absence representations mean
        // no column grants; the actual source catalog has absent column ACLs.
        Assert.Equal(0L, await Scalar<long>(owner, """
            SELECT count(*) FROM (VALUES (NULL::aclitem[]), ('{}'::aclitem[])) input(acl)
            CROSS JOIN LATERAL aclexplode(CASE WHEN cardinality(input.acl)>0
                THEN input.acl ELSE NULL::aclitem[] END)
            """, ct));
        Assert.True(await Scalar<bool>(owner, """
            SELECT EXISTS (SELECT 1 FROM pg_attribute WHERE attrelid='personnel.employee_revision'::regclass
                AND attnum>0 AND NOT attisdropped AND attacl IS NULL)
            """, ct));
        await hr.Database.MigrateAsync(ct);
        Assert.False(hr.Database.HasPendingModelChanges());
        await Execute(owner, "RESET ROLE", ct);
        Assert.True(await Scalar<bool>(owner, "SELECT personnel.transfer_workplace_head_grants_ok()", ct));

        async Task Compare()
        {
            // The test administrator only (disposable database) compares exact
            // eight-field values; this comparison is never an application port.
            Assert.Equal(0L, await Scalar<long>(owner, """
                WITH expected AS (
                    SELECT DISTINCT ON (tenant_id,company_id,employee_id)
                        tenant_id,company_id,employee_id,revision,membership_id,branch_id,team_id,active
                    FROM personnel.employee_revision ORDER BY tenant_id,company_id,employee_id,revision DESC),
                actual AS (SELECT tenant_id,company_id,employee_id,revision,membership_id,branch_id,team_id,active
                    FROM personnel.transfer_workplace_head)
                SELECT count(*) FROM (
                    (SELECT * FROM expected EXCEPT SELECT * FROM actual)
                    UNION ALL (SELECT * FROM actual EXCEPT SELECT * FROM expected)) diff
                """, ct));
        }
        await Compare();
        Assert.Equal(1L, await Scalar<long>(owner, "SELECT count(*) FROM personnel.transfer_workplace_head", ct));
        Assert.Equal(2L, await Scalar<long>(owner, "SELECT revision FROM personnel.transfer_workplace_head", ct));

        // Actual post-upgrade registration, transfer back and inactive detach.
        await Execute(owner, "SET ROLE craftos_host_runtime", ct);
        var other = await directory.Register(tenant, company, new("TRANSFER-TWO", Details(old, null, true, null)), ct);
        Assert.Equal(1L, other.Revision);
        person = await directory.Revise(tenant, company, person.Id,
            new(person.Revision, Details(old, null, true, null)), ct);
        person = await directory.Revise(tenant, company, person.Id,
            new(person.Revision, Details(null, null, false, null, true)), ct);
        Assert.Equal(4L, person.Revision);
        await Execute(owner, "RESET ROLE", ct);
        await Compare();

        // A normal SQL caller with every exact GUC forged cannot read even
        // the key rows, alter a head, read the neutral metadata or invoke the
        // trigger. Test this only with disposable synthetic identities.
        async Task<NpgsqlConnection> Scoped()
        {
            var c = new NpgsqlConnection(connectionString);
            await c.OpenAsync(ct);
            await Execute(c, $"""
                SET ROLE craftos_host_runtime;
                SELECT set_config('craftos.tenant_id','{tenant:D}',false),
                    set_config('craftos.company_id','{company:D}',false),
                    set_config('craftos.actor_id','{actor.UserId:D}',false),
                    set_config('craftos.membership_id','{actor.MembershipId:D}',false),
                    set_config('craftos.operation','personnel.edit',false),
                    set_config('craftos.transfer_write_employee','{person.Id:D}',false),
                    set_config('craftos.transfer_write_revision','5',false)
                """, ct);
            return c;
        }
        await using (var scoped = await Scoped())
        {
            Assert.True(await Scalar<bool>(scoped, "SELECT personnel.transfer_workplace_head_grants_ok()", ct));
            Assert.Equal(0L, await Scalar<long>(scoped, "SELECT count(employee_id) FROM personnel.transfer_workplace_head", ct));
            Assert.Equal(0, await Execute(scoped, "UPDATE personnel.transfer_workplace_head SET revision=revision+1", ct));
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() =>
                Scalar<Guid>(scoped, "SELECT membership_id FROM personnel.transfer_workplace_head", ct))).SqlState);
            Assert.False(await Scalar<bool>(scoped, """
                SELECT has_function_privilege(current_user,'personnel.sync_transfer_workplace_head()','EXECUTE')
                """, ct));
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => Execute(scoped, $"""
                INSERT INTO personnel.transfer_workplace_head (tenant_id,company_id,employee_id,revision,active)
                VALUES ('{tenant:D}','{company:D}','{person.Id:D}',5,true)
                """, ct))).SqlState);
        }

        string Source(long revision) => $"""
            INSERT INTO personnel.employee_revision
                (tenant_id,company_id,employee_id,revision,name,job,branch_id,team_id,membership_id,active,actor_id,occurred_at)
            VALUES ('{tenant:D}','{company:D}','{person.Id:D}',{revision},'Test','Test',
                NULL,NULL,NULL,false,'{actor.UserId:D}',clock_timestamp())
            """;
        await using (var scoped = await Scoped())
            Assert.Equal("23514", (await Assert.ThrowsAsync<PostgresException>(() => Execute(scoped, Source(6), ct))).SqlState);
        await using (var competing = new NpgsqlConnection(connectionString))
        {
            await competing.OpenAsync(ct);
            await using var transaction = await competing.BeginTransactionAsync(ct);
            await Execute(competing, $"""
                SELECT pg_advisory_xact_lock(hashtext('craftos.personnel'),hashtext('{tenant:N}/{company:N}'))
                """, ct);
            await using var scoped = await Scoped();
            Assert.Equal("55P03", (await Assert.ThrowsAsync<PostgresException>(() => Execute(scoped, Source(5), ct))).SqlState);
            await transaction.RollbackAsync(ct);
        }
        Assert.Equal(4L, await Scalar<long>(owner, $"""
            SELECT max(revision) FROM personnel.employee_revision WHERE employee_id='{person.Id:D}'
            """, ct));
        await Compare();
        await Execute(owner, "SET ROLE craftos_host_runtime", ct);
        person = await directory.Revise(tenant, company, person.Id,
            new(person.Revision, Details(next, team, true, member, true)), ct);
        Assert.Equal(5L, person.Revision);
        await Execute(owner, "RESET ROLE", ct);
        await Compare();

        // Simulate a missing mirror inside a transaction, never as a repair.
        // The attempted next append must fail, and rollback restores both.
        await using (var mutation = await owner.BeginTransactionAsync(ct))
        {
            await Execute(owner, $"DELETE FROM personnel.transfer_workplace_head WHERE employee_id='{person.Id:D}'", ct);
            await Execute(owner, $"""
                SET LOCAL ROLE craftos_host_runtime;
                SELECT set_config('craftos.tenant_id','{tenant:D}',true),
                    set_config('craftos.company_id','{company:D}',true),
                    set_config('craftos.actor_id','{actor.UserId:D}',true),
                    set_config('craftos.membership_id','{actor.MembershipId:D}',true),
                    set_config('craftos.operation','personnel.edit',true)
                """, ct);
            Assert.Equal("23514", (await Assert.ThrowsAsync<PostgresException>(() => Execute(owner, Source(6), ct))).SqlState);
            await mutation.RollbackAsync(ct);
        }
        await Compare();

        async Task Drift(string change, string restore)
        {
            await Execute(owner, change, ct);
            try { Assert.False(await Scalar<bool>(owner, "SELECT personnel.transfer_workplace_head_grants_ok()", ct)); }
            finally { await Execute(owner, restore, ct); }
            Assert.True(await Scalar<bool>(owner, "SELECT personnel.transfer_workplace_head_grants_ok()", ct));
        }
        await Drift("ALTER TABLE personnel.employee_revision DISABLE TRIGGER transfer_workplace_head_sync",
            "ALTER TABLE personnel.employee_revision ENABLE TRIGGER transfer_workplace_head_sync");
        await Drift("GRANT SELECT (membership_id) ON personnel.transfer_workplace_head TO craftos_host_runtime",
            "REVOKE SELECT (membership_id) ON personnel.transfer_workplace_head FROM craftos_host_runtime");
        await Drift("REVOKE SELECT (revision) ON personnel.transfer_workplace_head FROM craftos_host_runtime",
            "GRANT SELECT (revision) ON personnel.transfer_workplace_head TO craftos_host_runtime");
        await Drift("GRANT SELECT (revision) ON personnel.transfer_workplace_head TO qa_transfer_workplace_other",
            "REVOKE SELECT (revision) ON personnel.transfer_workplace_head FROM qa_transfer_workplace_other");
        await Drift("GRANT SELECT ON personnel.employee_revision TO qa_transfer_workplace_other",
            "REVOKE SELECT ON personnel.employee_revision FROM qa_transfer_workplace_other");
        await Drift("ALTER TABLE personnel.employee_revision DROP CONSTRAINT fk_employee_revision_home",
            "ALTER TABLE personnel.employee_revision ADD CONSTRAINT fk_employee_revision_home FOREIGN KEY (tenant_id,company_id,employee_id) REFERENCES personnel.employee(tenant_id,company_id,id) ON DELETE RESTRICT");
        await Drift("ALTER POLICY authorized_read ON personnel.employee_revision USING (true)",
            "ALTER POLICY authorized_read ON personnel.employee_revision USING (current_setting('craftos.operation', true) IN ('personnel.read','personnel.edit'))");

        // An inert projection may be rebuilt without losing original history.
        // Future exact dependent vote links must prevent this Down (no CASCADE).
        var count = await Scalar<long>(owner, "SELECT count(*) FROM personnel.employee_revision", ct);
        await Execute(owner, "SET ROLE craftos_personnel_owner", ct);
        await hr.Database.MigrateAsync("20261223062841_WarningRules", ct);
        await Execute(owner, "RESET ROLE", ct);
        Assert.True(await Scalar<bool>(owner, "SELECT to_regclass('personnel.transfer_workplace_head') IS NULL", ct));
        Assert.Equal(count, await Scalar<long>(owner, "SELECT count(*) FROM personnel.employee_revision", ct));
        await Execute(owner, "SET ROLE craftos_personnel_owner", ct);
        await hr.Database.MigrateAsync(ct);
        await Execute(owner, "RESET ROLE", ct);
        await Compare();
        Assert.True(await Scalar<bool>(owner, "SELECT personnel.transfer_workplace_head_grants_ok()", ct));
    }

    // Actual private logical restore comparison; metadata, source and mirror are
    // captured only as exact count/hash. No personnel field is returned.
    internal static async Task<string[]> SnapshotAsync(string connectionString, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        Assert.True(await Scalar<bool>(connection, "SELECT personnel.transfer_workplace_head_grants_ok()", ct));
        Assert.True(await Scalar<bool>(connection,
            "SELECT to_regclass('personnel.transfer_workplace_source_contract') IS NULL", ct));
        var snapshots = new List<string>();
        foreach (var table in new[] { "employee", "employee_revision", "transfer_workplace_head" })
            snapshots.Add(await Scalar<string>(connection, $"""
                SELECT count(*)::text || '|' || coalesce(encode(sha256(convert_to(
                    string_agg(to_jsonb(r)::text, '' ORDER BY to_jsonb(r)::text COLLATE "C"),'UTF8')),'hex'),'')
                FROM personnel.{table} r
                """, ct));
        Assert.All(snapshots, value => Assert.True(int.Parse(value.Split('|')[0],
            System.Globalization.CultureInfo.InvariantCulture) > 0));
        return snapshots.ToArray();
    }
}
