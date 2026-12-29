using System.Security.Cryptography;
using System.Text;
using CraftOS.TimeTracking;
using Docker.DotNet;
using CraftOS.Identity;
using CraftOS.Identity.Contracts.V1;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OtpNet;
using Xunit;
using static CraftOS.Identity.FirstAdminClaim;

namespace CraftOS.PostgreSql.Tests;

// Explicit QA overlay only. Uses its own freshly migrated disposable host fixture.
// No connection discovery, persistent keys, operator endpoint or production migration.
// Tested trust boundary is the writer's transaction, not arbitrary owner SQL.
public sealed partial class ReferenceMigrationTests
{
    private const string Handle = "fixture.first";
    private const string Name = "Synthetic Operator";
    private static string Identity(string handle) => AccessKeys.Digest(handle + "\n" + Name);
    private sealed class ClaimClosed : Exception { }
    private sealed class Injected : Exception { }
    private enum Stop { None, Audit, Consume, Account, Login, Factor, WrongName, WrongHash, WrongStep, LostReply }

    private static NpgsqlCommand Sql(NpgsqlConnection c, string sql, params object[] values)
    {
        var command = new NpgsqlCommand(sql, c);
        foreach (var value in values) command.Parameters.Add(new NpgsqlParameter { Value = value });
        return command;
    }

    private static async Task One(NpgsqlConnection c, CancellationToken ct, string sql, params object[] values)
    {
        await using var command = Sql(c, sql, values);
        if (await command.ExecuteNonQueryAsync(ct) != 1) throw new InvalidOperationException("Unexpected row count");
    }

    private static async Task<T> Read<T>(NpgsqlConnection c, CancellationToken ct, string sql, params object[] values)
    {
        await using var command = Sql(c, sql, values);
        return Assert.IsType<T>(await command.ExecuteScalarAsync(ct));
    }

    private static async Task Exec(NpgsqlConnection c, string sql, CancellationToken ct)
    {
        await using var command = Sql(c, sql);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task Lock(NpgsqlConnection c, CancellationToken ct)
    {
        if (!await Read<bool>(c, ct, "SELECT session_user=current_user AND current_user='craftos_host_migrator'"))
            throw new InvalidOperationException();
        await Exec(c, """
            SET LOCAL ROLE craftos_identity_owner;
            SET LOCAL search_path=pg_catalog;
            SELECT pg_advisory_xact_lock(411, 1);
            """, ct);
    }

    private static async Task Reserve(NpgsqlConnection c, Binding b, CancellationToken ct) =>
        await One(c, ct, """
            INSERT INTO identity.installation_bootstrap_claim
                (installation_id,claim_id,target_id,freshness_digest,target_identity_digest,
                 activation_digest,activated_at,expires_at) VALUES ($1,$2,$3,$4,$5,$6,$7,$8)
            """, b.InstallationId, b.ClaimId, b.TargetId, b.FreshnessDigest, b.TargetIdentityDigest,
            b.ActivationDigest, b.ActivatedAt, b.ExpiresAt);

    // Resolve only this exact receipt after uncertain commit. Never issue another write.
    private static async Task<bool> Receipt(NpgsqlConnection c, Binding b, CancellationToken ct) =>
        await Read<bool>(c, ct, """
            SELECT EXISTS (SELECT FROM identity.installation_bootstrap_claim c
                JOIN identity.installation_bootstrap_audit a USING(claim_id)
                WHERE c.state='consumed' AND a.action='consume' AND a.occurred_at=c.consumed_at
                AND a.origin='local_operator' AND c.installation_id=$1 AND c.claim_id=$2 AND c.target_id=$3
                AND c.freshness_digest=$4 AND c.target_identity_digest=$5 AND c.activation_digest=$6
                AND c.activated_at=$7 AND c.expires_at=$8)
            """, b.InstallationId, b.ClaimId, b.TargetId, b.FreshnessDigest, b.TargetIdentityDigest,
            b.ActivationDigest, b.ActivatedAt, b.ExpiresAt);

    // Compare every pre-existing Identity ACL, policy and trigger before commit.
    private const string Existing = """
        WITH old AS (SELECT oid,relname,relacl FROM pg_class WHERE relnamespace='identity'::regnamespace
            AND relname NOT IN ('installation_bootstrap_claim','installation_bootstrap_audit') AND relkind='r')
        SELECT string_agg(item,E'\n' ORDER BY item COLLATE "C") FROM (
            SELECT o::text item FROM old o
            UNION ALL SELECT a::text FROM pg_attribute a JOIN old o ON o.oid=a.attrelid
            UNION ALL SELECT t::text FROM pg_trigger t JOIN old o ON o.oid=t.tgrelid
            UNION ALL SELECT p::text FROM pg_policy p JOIN old o ON o.oid=p.polrelid
                WHERE (o.relname,p.polname) NOT IN (('account','bootstrap_account'),
                    ('login_key','bootstrap_login'),('second_factor','bootstrap_factor'))
        ) parts
        """;

    private const string Boundary = """
        WITH owned AS (SELECT * FROM pg_class WHERE relnamespace='identity'::regnamespace
            AND relname IN ('installation_bootstrap_claim','installation_bootstrap_audit')),
        policies AS (SELECT c.relname,p.* FROM pg_policy p JOIN pg_class c ON c.oid=p.polrelid
            WHERE c.relnamespace='identity'::regnamespace AND (c.oid IN (SELECT oid FROM owned)
                OR p.polname IN ('bootstrap_account','bootstrap_login','bootstrap_factor')))
        SELECT (SELECT count(*)=2 AND bool_and(c.relowner=current_user::regrole AND c.relrowsecurity
            AND c.relforcerowsecurity AND row_security_active(c.oid)
            AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
            AND NOT has_any_column_privilege('craftos_host_runtime',c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
            AND NOT EXISTS (SELECT FROM aclexplode(coalesce(c.relacl,acldefault('r',c.relowner))) a
                WHERE a.grantee<>c.relowner OR a.grantor<>c.relowner)
            AND NOT EXISTS (SELECT FROM pg_attribute WHERE attrelid=c.oid AND cardinality(attacl)>0)) FROM owned c)
        AND (SELECT count(*)=2 AND bool_and(p.proowner=current_user::regrole AND NOT p.prosecdef
            AND NOT has_function_privilege('craftos_host_runtime',p.oid,'EXECUTE')
            AND NOT EXISTS (SELECT FROM aclexplode(coalesce(p.proacl,acldefault('f',p.proowner))) a
                WHERE a.grantee<>p.proowner OR a.grantor<>p.proowner))
            FROM pg_proc p WHERE p.pronamespace='identity'::regnamespace
            AND p.proname IN ('consume_fixture','record_bootstrap_reservation'))
        AND (SELECT count(*)=8 AND bool_and(polroles=ARRAY[current_user::regrole::oid]
            AND (relname,polname,polcmd::text) IN (
                ('installation_bootstrap_claim','claim_read','r'),('installation_bootstrap_claim','claim_reserve','a'),
                ('installation_bootstrap_claim','consume','w'),('installation_bootstrap_audit','bootstrap_audit_read','r'),
                ('installation_bootstrap_audit','bootstrap_audit_append','a'),('account','bootstrap_account','a'),
                ('login_key','bootstrap_login','a'),('second_factor','bootstrap_factor','a'))) FROM policies)
        """;

    // Same salted SCRAM format as tools/bootstrap_host_db.py. Never pass cleartext to SQL.
    private static string Verifier(string secret)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = Rfc2898DeriveBytes.Pbkdf2(secret, salt, 4096, HashAlgorithmName.SHA256, 32);
        try
        {
            var stored = SHA256.HashData(HMACSHA256.HashData(key, "Client Key"u8));
            var server = HMACSHA256.HashData(key, "Server Key"u8);
            return $"SCRAM-SHA-256$4096:{Convert.ToBase64String(salt)}${Convert.ToBase64String(stored)}:{Convert.ToBase64String(server)}";
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    private const string Ready = """
        SELECT session_user=current_user AND current_user='craftos_host_runtime'
            AND identity.runtime_grants_ok() AND identity.access_grants_ok() AND identity.permission_grants_ok()
            AND identity.factor_grants_ok() AND identity.audit_grants_ok() AND identity.privacy_grants_ok()
            AND identity.offline_grants_ok() AND identity.personal_session_generation_grants_ok()
            AND identity.period_transfer_vote_proof_grants_ok() AND time_tracking.period_transfer_vote_journal_grants_ok()
        """;

    // Only the existing private rootless runner may supply the engine. No caller-supplied
    // connection, path, key or database.
    [Fact(Explicit = true)]
    public Task FirstAdminOwnedPostgres() => VerifyFirstAdminAsync(TestContext.Current.CancellationToken);

    private sealed class OwnedRelease(IAsyncDisposable database, Func<Task> attest) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await attest(); // The runner trap owns cleanup if attestation fails.
            await database.DisposeAsync();
        }
    }

    private static async Task VerifyFirstAdminAsync(CancellationToken ct)
    {
        async Task<string> Pinned(string relative, int size, string sha)
        {
            var path = Path.GetFullPath("../../../../../../", AppContext.BaseDirectory);
            foreach (var part in relative.Split('/'))
            {
                path = Path.Combine(path, part);
                if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
                    throw new InvalidDataException();
            }
            if (new FileInfo(path).Length != size) throw new InvalidDataException();
            await using var file = File.OpenRead(path);
            if (!file.CanSeek || file.Length != size) throw new InvalidDataException();
            var bytes = new byte[size];
            await file.ReadExactlyAsync(bytes, ct);
            if (file.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(bytes)) != sha)
                throw new InvalidDataException();
            return new UTF8Encoding(false, true).GetString(bytes);
        }

        var script = await Pinned("tests/integration/first_admin_reservation.sql", 15902,
            "F8728536FA769A65D57258BFDCF800064A9F4C23209662E04E251461B8DE8714");
        var roles = await Pinned("infrastructure/docker/host-roles.sql", 52205,
            "BABB79AB2AA13F4E3434504CCE7E5C03B3C2D6E684993755800D35073D5C663A");
        // Bind the actual private policy in tests only. Signature drift fails before container creation.
        var validate = typeof(SignInService).GetMethod("ValidatePassword",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?.CreateDelegate<Func<string?, UserAccount, string>>() ?? throw new MissingMethodException();
        var (endpoint, run) = PodmanEndpoint();
        var probe = await Pinned("tests/integration/CraftOS.PostgreSql.Tests/first_admin_runner.py", 6262,
            "9256313E93152141634663F99F4FBD6F11AEC2F475FEDE7C3125782F431BB675");
        async Task Attest()
        {
            if (PodmanEndpoint() != (endpoint, run)) throw new InvalidOperationException();
            var start = new System.Diagnostics.ProcessStartInfo("/usr/bin/python3")
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetFullPath("../../../../../../", AppContext.BaseDirectory),
                ArgumentList = { "-I", "-B", "-c", probe }
            };
            using var process = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException();
            await process.WaitForExitAsync(CancellationToken.None);
            if (process.ExitCode != 0) throw new InvalidOperationException("Unverified private runner");
        }
        await Attest();
        var database = CreateContainer(privateProof: true);
        await using var release = new OwnedRelease(database, Attest);
        await StartAsync(database, ct, Attest);
        await Attest();
        using var api = new DockerClientBuilder().WithEndpoint(endpoint).Build();
        var image = await api.Images.InspectImageAsync(Image, ct);
        var port = database.GetMappedPublicPort(5432);
        async Task Inspect()
        {
            await Attest();
            var info = await api.Containers.InspectContainerAsync(database.Id, ct);
            Assert.Equal(database.Id, info.ID);
            Assert.NotNull(info.Config);
            Assert.NotNull(info.Config.Labels);
            Assert.NotNull(info.HostConfig);
            Assert.NotNull(info.State);
            Assert.NotNull(info.NetworkSettings);
            Assert.NotNull(info.NetworkSettings.Ports);
            Assert.Equal("postgres", info.Config.User);
            Assert.False(info.HostConfig.Privileged);
            Assert.True(info.State.Running && info.Image == image.ID && info.Config.Image == Image);
            Assert.Equal(run, info.Config.Labels["org.craftos.test.postgresql-run"]);
            var mapping = Assert.Single(info.NetworkSettings.Ports);
            Assert.Equal(PortKey, mapping.Key);
            Assert.NotNull(mapping.Value);
            var binding = Assert.Single(mapping.Value);
            Assert.Equal(Loopback, binding.HostIP);
            Assert.True(ushort.TryParse(binding.HostPort, out var actual) && actual > 0 && actual == port);
        }
        await Inspect();
        await Attest();
        RequireSuccess(await database.ExecAsync(["/bin/sh", "-ec", """
            uid=$(id -u postgres)
            test "$uid" -gt 0 && test "$(id -u)" = "$uid" || exit 1
            awk -v u="$uid" '$1=="Uid:" {ok=($2==u && $3==u && $4==u && $5==u)} END {exit !ok}' /proc/1/status
            """], ct));
        await Attest();
        // host-roles.sql requires this name. CREATE must succeed on our new cluster.
        RequireSuccess(await SqlAsync(database, ct, "--command", "CREATE DATABASE craftos TEMPLATE template0"));
        const string marker = """
            SELECT system_identifier::text || '/' || oid::text || '/' || datname || '/' ||
                extract(epoch from pg_postmaster_start_time())::text
            FROM pg_control_system(), pg_database WHERE datname='craftos'
            """;
        await Attest();
        var peer = await SqlAsync(database, ct, "--command", marker);
        RequireSuccess(peer);
        var stamp = peer.Stdout.Trim();
        Assert.Matches(@"^\d+/\d+/craftos/\d+\.\d+$", stamp);
        NpgsqlConnection Local(string role, string password) => new(new NpgsqlConnectionStringBuilder
        {
            Host = Loopback, Port = port, Database = "craftos", Username = role, Password = password,
            Pooling = false, IncludeErrorDetail = false, LogParameters = false, Timeout = 5
        }.ConnectionString);
        var admin = new NpgsqlConnectionStringBuilder(database.GetConnectionString());
        await using var qa = Local("postgres", admin.Password ?? throw new InvalidOperationException());
        await qa.OpenAsync(ct);
        Assert.Equal(stamp, await Read<string>(qa, ct, marker));
        Assert.True(await Read<bool>(qa, ct, """
            SELECT current_user=session_user AND current_user='postgres' AND current_database()='craftos'
                AND NOT EXISTS (SELECT FROM pg_roles WHERE rolname LIKE 'craftos%')
                AND NOT EXISTS (SELECT FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname NOT IN ('public','information_schema'))
                AND NOT EXISTS (SELECT FROM pg_class WHERE relnamespace='public'::regnamespace)
                AND NOT EXISTS (SELECT FROM pg_stat_activity WHERE backend_type='client backend' AND pid<>pg_backend_pid())
            """));
        var migrationKey = RandomNumberGenerator.GetHexString(64);
        var runtimeKey = RandomNumberGenerator.GetHexString(64);
        await using (var bootstrap = await qa.BeginTransactionAsync(ct))
        {
            await Exec(qa, roles, ct);
            await Exec(qa, $"ALTER ROLE craftos_host_migrator PASSWORD '{Verifier(migrationKey)}';" +
                $"ALTER ROLE craftos_host_runtime PASSWORD '{Verifier(runtimeKey)}';", ct);
            await bootstrap.CommitAsync(ct);
        }
        await using var setup = Local("craftos_host_migrator", migrationKey);
        await using var other = Local("craftos_host_migrator", migrationKey);
        await using var app = Local("craftos_host_runtime", runtimeKey);
        foreach (var c in new[] { setup, other, app }) await c.OpenAsync(ct);
        async Task Exclusive()
        {
            await Inspect();
            Assert.Equal(stamp, await Read<string>(qa, ct, marker));
            Assert.True(await Read<bool>(qa, ct, """
                SELECT count(*)=4 AND bool_and(datid=(SELECT oid FROM pg_database WHERE datname='craftos')
                    AND CASE WHEN pid=pg_backend_pid() THEN usename='postgres'
                        WHEN pid IN ($1,$2) THEN usename='craftos_host_migrator'
                        WHEN pid=$3 THEN usename='craftos_host_runtime' ELSE false END)
                FROM pg_stat_activity WHERE backend_type='client backend'
                """, setup.ProcessID, other.ProcessID, app.ProcessID));
        }
        await Exclusive();
        await Exec(setup, "SET ROLE craftos_identity_owner", ct);
        await using (var identity = Context(setup))
        {
            await identity.Database.MigrateAsync("20261223161000_PersonalSessionGenerations", ct);
            await Exec(setup, "RESET ROLE; SET ROLE craftos_time_tracking_owner", ct);
            var options = new DbContextOptionsBuilder<TimeTrackingDbContext>();
            TimeTrackingDbContext.Configure(options, setup);
            await using var time = new TimeTrackingDbContext(options.Options);
            await time.Database.MigrateAsync("20261223150156_PeriodTransferMetadataPins", ct);
            await PeriodProjectionUpgrade.Complete(time, ct);
            await time.Database.MigrateAsync("20261223210500_PeriodTransferProofReferences", ct);
            Assert.Equal(time.Database.GetMigrations().ToArray(), (await time.Database.GetAppliedMigrationsAsync(ct)).ToArray());
            await Exec(setup, "RESET ROLE; SET ROLE craftos_identity_owner", ct);
            await identity.Database.MigrateAsync("20261223211000_PeriodTransferVoteProof", ct);
            Assert.Equal(identity.Database.GetMigrations().ToArray(), (await identity.Database.GetAppliedMigrationsAsync(ct)).ToArray());
            await Exec(setup, "RESET ROLE", ct);
        }
        await Exclusive();
        await Exec(qa, """
            DO $empty$
            DECLARE r record; populated boolean;
            BEGIN
                IF (SELECT count(*)=1 AND bool_and(id=1 AND revision=0 AND allowed='{}' AND denied='{}')
                    FROM identity.network_policy) IS NOT TRUE OR EXISTS (
                    SELECT FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
                    WHERE nspname !~ '^pg_' AND nspname<>'information_schema' AND c.relkind IN ('r','p','m','f')
                    AND (nspname NOT IN ('identity','time_tracking') OR c.relowner<>n.nspowner OR c.relkind<>'r'))
                THEN RAISE EXCEPTION 'Unexpected seed or schema'; END IF;
                FOR r IN SELECT schemaname,tablename FROM pg_tables
                    WHERE schemaname IN ('identity','time_tracking') AND tablename<>'__ef_migrations_history'
                    AND NOT (schemaname='identity' AND tablename='network_policy')
                LOOP
                    EXECUTE format('SELECT EXISTS (SELECT FROM %I.%I)',r.schemaname,r.tablename) INTO populated;
                    IF populated THEN RAISE EXCEPTION 'Unexpected business data'; END IF;
                END LOOP;
            END $empty$;
            """, ct);
        Assert.True(await Read<bool>(app, ct, Ready));
        // As in host_smoke, postgres runs the complete pinned BEGIN/SET LOCAL ROLE/ROLLBACK
        // script. Both probes run under their real roles. Check absence on the same backend.
        await Exclusive();
        await Exec(qa, script, ct);
        Assert.True(await Read<bool>(qa, ct, """
            SELECT current_user=session_user AND current_user='postgres'
                AND to_regclass('identity.installation_bootstrap_claim') IS NULL
                AND to_regclass('identity.installation_bootstrap_audit') IS NULL
                AND to_regprocedure('identity.record_bootstrap_reservation()') IS NULL
                AND to_regprocedure('identity.consume_fixture()') IS NULL
            """));
        await Exclusive();
        await using (var schema = await setup.BeginTransactionAsync(ct))
        {
            await Lock(setup, ct);
            var before = await Read<string>(setup, ct, Existing);
            var start = script.IndexOf("DO $preflight$", StringComparison.Ordinal);
            var end = script.IndexOf("-- Rollback-only", StringComparison.Ordinal);
            await Exec(setup, script[start..end] + Extension, ct);
            Assert.True(await Read<bool>(setup, ct, Boundary));
            Assert.True(before == await Read<string>(setup, ct, Existing));
            await schema.CommitAsync(ct);
            Assert.True(await Read<bool>(app, ct, Ready));
        }

        IdentityDbContext Context(NpgsqlConnection c)
        {
            var options = new DbContextOptionsBuilder<IdentityDbContext>();
            IdentityDbContext.Configure(options, c);
            return new IdentityDbContext(options.Options);
        }
        await using var db = Context(app);
        var keys = new EphemeralDataProtectionProvider();
        var hasher = new PasswordHasher<string>();
        var proof = new FactorProof(db, keys, hasher);
        var activation = AccessKeys.Create("ac_");
        var recovery = AccessKeys.Create("rc_");
        var password = RandomNumberGenerator.GetHexString(48);
        var now = await Read<DateTime>(setup, ct, "SELECT clock_timestamp()");
        var fresh = new Freshness(Guid.NewGuid(), RandomNumberGenerator.GetHexString(64));
        var intent = new OperatorIntent(Guid.NewGuid(), Guid.NewGuid(), Identity(Handle), AccessKeys.Digest(activation),
            now, now.AddMinutes(15));
        var b = new Binding(Origin.ProvenNewEmpty, fresh.InstallationId, intent.ClaimId, intent.TargetId,
            fresh.Digest, intent.TargetIdentityDigest, intent.ActivationDigest, now, intent.ExpiresAt);
        var initial = Assert.IsType<FirstAdminClaim>(FromNewInstallation(fresh, intent, b));
        FirstAdminClaim pending;
        var seed = RandomNumberGenerator.GetBytes(20);
        var totp = new Totp(seed);

        long committedStep = 0;
        async Task Unchanged(bool consumed = false, bool recovered = false)
        {
            Assert.True(await Read<bool>(qa, ct, """
                SELECT (SELECT count(*) FROM identity.installation_bootstrap_claim)=1
                    AND (SELECT count(*) FROM identity.installation_bootstrap_audit)=CASE WHEN $10 THEN 2 ELSE 1 END
                    AND EXISTS (SELECT FROM identity.installation_bootstrap_claim c
                        JOIN identity.installation_bootstrap_audit a USING(claim_id)
                        WHERE c.singleton=1 AND installation_id=$1 AND c.claim_id=$2 AND target_id=$3
                        AND freshness_digest=$4 AND target_identity_digest=$5 AND activation_digest=$6
                        AND activated_at=$7 AND expires_at=$8 AND reserved_at=$9
                        AND a.action='reserve' AND a.origin='local_operator' AND a.occurred_at=$9
                        AND CASE WHEN $10 THEN c.state='consumed' AND c.writing_xid IS NOT NULL
                            AND EXISTS (SELECT FROM identity.installation_bootstrap_audit
                                WHERE claim_id=$2 AND action='consume' AND origin='local_operator' AND occurred_at=c.consumed_at)
                            AND EXISTS (SELECT FROM identity.login_key WHERE user_id=$3 AND revision=1
                                AND c.password_binding=sha256(convert_to(password_hash,'UTF8')))
                            AND ($11 OR EXISTS (SELECT FROM identity.second_factor WHERE user_id=$3 AND last_step=$12
                                AND c.factor_binding=sha256(protected_key || convert_to(recovery_digest,'UTF8') || int8send(last_step))))
                        ELSE c.state='pending' AND c.consumed_at IS NULL AND c.writing_xid IS NULL
                            AND c.password_binding IS NULL AND c.factor_binding IS NULL END)
                    AND (SELECT count(*) FROM identity.account)=$10::int
                    AND (NOT $10 OR EXISTS (SELECT FROM identity.account WHERE id=$3 AND enabled
                        AND handle=$13 AND display_name=$14 AND revision=1))
                    AND (SELECT count(*) FROM identity.login_key)=$10::int
                    AND (SELECT count(*) FROM identity.second_factor)=($10 AND NOT $11)::int
                    AND NOT EXISTS(SELECT FROM identity.access_grant)
                    AND NOT EXISTS(SELECT FROM identity.personal_session_generation)
                    AND (SELECT count(*) FROM identity.access_audit)=$11::int
                    AND (NOT $11 OR EXISTS (SELECT FROM identity.access_audit WHERE user_id=$3 AND actor_id=$3
                        AND grant_id IS NULL AND action='factors.recovered'))
                """, b.InstallationId, b.ClaimId, b.TargetId, b.FreshnessDigest, b.TargetIdentityDigest,
                b.ActivationDigest, b.ActivatedAt, b.ExpiresAt, pending.ObservedAt, consumed, recovered, committedStep, Handle, Name));
        }

        async Task Write(string token, string handle, string phrase, string code, Stop stop)
        {
            var c = setup;
            await using var tx = await c.BeginTransactionAsync(ct);
            await Lock(c, ct);
            if (stop == Stop.Audit)
                await Exec(c, "ALTER TABLE identity.installation_bootstrap_audit ADD CONSTRAINT reject_consume CHECK(action <> 'consume')", ct);
            // Read after waiting. The singleton stays locked through commit.
            DateTime reserved;
            await using (var q = Sql(c, """
                SELECT reserved_at FROM identity.installation_bootstrap_claim
                WHERE singleton=1 AND state='pending' AND installation_id=$1 AND claim_id=$2 AND target_id=$3
                    AND freshness_digest=$4 AND target_identity_digest=$5 AND activation_digest=$6
                    AND activated_at=$7 AND expires_at=$8 FOR UPDATE
                """, b.InstallationId, b.ClaimId, b.TargetId, b.FreshnessDigest, b.TargetIdentityDigest,
                b.ActivationDigest, b.ActivatedAt, b.ExpiresAt))
                reserved = await q.ExecuteScalarAsync(ct) is DateTime at && at == pending.ObservedAt
                    ? at : throw new ClaimClosed();
            var checkedAt = await Read<DateTime>(c, ct, "SELECT clock_timestamp()");
            if (checkedAt < reserved || checkedAt >= b.ExpiresAt || handle != Handle || Identity(handle) != b.TargetIdentityDigest ||
                !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(b.ActivationDigest),
                    Convert.FromHexString(AccessKeys.Digest(token)))) throw new UnauthorizedAccessException();

            var normalized = validate(phrase, new UserAccount(b.TargetId, handle, Name, "system", "standard", true, 1));
            var hash = hasher.HashPassword(handle, normalized);
            Assert.True(hasher.VerifyHashedPassword(handle, hash, normalized) == PasswordVerificationResult.Success);
            var step = FactorProof.Verify(seed, code);
            var key = proof.ForKey(b.TargetId).Protect(seed);
            var digest = AccessKeys.Digest(recovery);
            var verified = await Read<DateTime>(c, ct, "SELECT clock_timestamp()");
            if (verified < checkedAt || pending.Evaluate(Command.FinalizeClaim,
                new(InstallationStatus.Pending, b, verified), verified,
                new(b, checkedAt), new(b, verified), new(b, verified)).Decision != Proposal.OperatorConsume)
                throw new UnauthorizedAccessException();

            // Compare against the exact locked row. The trigger also inserts the consume audit.
            await One(c, ct, """
                UPDATE identity.installation_bootstrap_claim SET state='consumed',
                    password_binding=sha256(convert_to($1,'UTF8')),
                    factor_binding=sha256($2::bytea || convert_to($3,'UTF8') || int8send($4))
                WHERE singleton=1 AND state='pending' AND claim_id=$5 AND target_id=$6
                    AND clock_timestamp() >= $7 AND clock_timestamp() < expires_at
                """, hash, key, digest, step, b.ClaimId, b.TargetId, verified);
            if (stop == Stop.Consume) throw new Injected();
            await One(c, ct, """
                INSERT INTO identity.account(id,handle,display_name,theme,density,enabled,revision)
                VALUES ($1,$2,$3,'system','standard',true,1)
                """, b.TargetId, handle, stop == Stop.WrongName ? Name + " changed" : Name);
            if (stop == Stop.Account) throw new Injected();
            await One(c, ct, """
                INSERT INTO identity.login_key(user_id,password_hash,code_digest,activate_before,revision)
                VALUES ($1,$2,NULL,NULL,1)
                """, b.TargetId, stop == Stop.WrongHash ? hash + "x" : hash);
            if (stop == Stop.Login) throw new Injected();
            await One(c, ct, """
                INSERT INTO identity.second_factor(user_id,protected_key,recovery_digest,last_step)
                VALUES ($1,$2,$3,$4)
                """, b.TargetId, key, digest, stop == Stop.WrongStep ? step + 1 : step);
            if (stop == Stop.Factor) throw new Injected();
            Assert.True(await Receipt(c, b, ct));
            Assert.True(await Read<bool>(c, ct, """
                SELECT writing_xid=pg_current_xact_id() AND clock_timestamp() >= consumed_at
                    AND consumed_at >= $1 AND clock_timestamp() < expires_at
                FROM identity.installation_bootstrap_claim WHERE singleton=1
                """, verified));
            // A last precommit sample cannot prove the physical commit timestamp.
            await tx.CommitAsync(ct);
            committedStep = step;
            if (stop == Stop.LostReply) throw new Injected(); // Simulated after success, no network fault.
        }

        try
        {
            // Expiry between reservation and attempted transition, entirely rolled back.
            await using (var expiry = await setup.BeginTransactionAsync(ct))
            {
                await Lock(setup, ct);
                var start = await Read<DateTime>(setup, ct, "SELECT clock_timestamp()");
                var end = start.AddSeconds(2);
                await Reserve(setup, b with { ActivatedAt = start, ExpiresAt = end }, ct);
                await using var wait = Sql(setup, "SELECT pg_sleep_until($1)", end);
                await wait.ExecuteNonQueryAsync(ct);
                await using var expired = Sql(setup, """
                    UPDATE identity.installation_bootstrap_claim SET state='consumed',
                        password_binding=sha256('x'::bytea),factor_binding=sha256('y'::bytea)
                    WHERE state='pending' AND clock_timestamp()<expires_at
                    """);
                Assert.Equal(0, await expired.ExecuteNonQueryAsync(ct));
                await expiry.RollbackAsync(ct);
            }

            await using (var reservation = await setup.BeginTransactionAsync(ct))
            await using (var rival = await other.BeginTransactionAsync(ct))
            {
                await Lock(setup, ct);
                await Exec(other, "SET LOCAL ROLE craftos_identity_owner", ct);
                Assert.False(await Read<bool>(other, ct, "SELECT pg_try_advisory_xact_lock(411, 1)"));
                await Reserve(setup, b, ct);
                var at = await Read<DateTime>(setup, ct, "SELECT reserved_at FROM identity.installation_bootstrap_claim");
                var proposal = initial.Evaluate(Command.Reserve, new(InstallationStatus.NewEmpty, b, at), at);
                Assert.Equal(Proposal.OperatorReserve, proposal.Decision);
                pending = proposal.Next;
                await Exec(other, "SET LOCAL lock_timeout='3s'", ct);
                var waiting = Exec(other, "SELECT pg_advisory_xact_lock(411, 1)", ct);
                var committed = false;
                var blocked = false;
                try
                {
                    for (var i = 0; i < 50 && !waiting.IsCompleted; i++)
                    {
                        blocked = await Read<bool>(qa, ct, "SELECT $1=ANY(pg_blocking_pids($2))",
                            setup.ProcessID, other.ProcessID);
                        if (blocked) break;
                        await Task.Delay(20, ct);
                    }
                    Assert.True(blocked && !waiting.IsCompleted);
                    await reservation.CommitAsync(ct);
                    committed = true;
                }
                finally
                {
                    if (!committed) await reservation.RollbackAsync(ct);
                    await waiting;
                }
                var duplicate = await Assert.ThrowsAsync<PostgresException>(() =>
                    Reserve(other, b with { ClaimId = Guid.NewGuid() }, ct));
                Assert.Equal("23505", duplicate.SqlState);
                Assert.Equal("pk_bootstrap_singleton", duplicate.ConstraintName);
                await rival.RollbackAsync(ct);
            }
            await Unchanged();
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                Write(AccessKeys.Create("ac_"), Handle, password, totp.ComputeTotp(), Stop.None));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                Write(activation, "fixture.other", password, totp.ComputeTotp(), Stop.None));
            var invalid = await Assert.ThrowsAsync<AccountException>(() =>
                Write(activation, Handle, "short", totp.ComputeTotp(), Stop.None));
            Assert.Equal(AccountError.Invalid, invalid.Error);
            var time = DateTime.UtcNow;
            var wrong = Enumerable.Range(0, 10).Select(i => new string((char)('0'+i), 6))
                .First(v => Enumerable.Range(-1, 3).All(n => v != totp.ComputeTotp(time.AddSeconds(n*30))));
            var bad = await Assert.ThrowsAsync<AccountException>(() => Write(activation, Handle, password, wrong, Stop.None));
            Assert.Equal(AccountError.Unauthorized, bad.Error);
            await Unchanged();
            var failure = await Assert.ThrowsAsync<PostgresException>(() =>
                Write(activation, Handle, password, totp.ComputeTotp(), Stop.Audit));
            Assert.Equal("23514", failure.SqlState);
            Assert.Equal("reject_consume", failure.ConstraintName);
            await Unchanged();
            foreach (var stop in new[] { Stop.Consume, Stop.Account, Stop.Login, Stop.Factor })
            {
                await Assert.ThrowsAsync<Injected>(() => Write(activation, Handle, password, totp.ComputeTotp(), stop));
                await Unchanged();
            }

            foreach (var stop in new[] { Stop.WrongName, Stop.WrongHash, Stop.WrongStep })
            {
                var rejected = await Assert.ThrowsAsync<PostgresException>(() =>
                    Write(activation, Handle, password, totp.ComputeTotp(), stop));
                Assert.Equal("42501", rejected.SqlState);
                await Unchanged();
            }
            var accepted = totp.ComputeTotp();
            await Assert.ThrowsAsync<Injected>(() => Write(activation, Handle, password, accepted, Stop.LostReply));
            await using (var resolve = await setup.BeginTransactionAsync(ct))
            {
                await Lock(setup, ct);
                Assert.False(await Receipt(setup, b with { TargetId = Guid.NewGuid() }, ct));
                Assert.True(await Receipt(setup, b, ct));
                await resolve.RollbackAsync(ct);
            }
            await Unchanged(consumed: true);
            // Deliberate negative probe, never part of receipt resolution.
            await Assert.ThrowsAsync<ClaimClosed>(() => Write(activation, Handle, password, accepted, Stop.None));
            await Unchanged(consumed: true);
            // Require a still-valid code and the same verified step on both sides of the replay.
            await using var observed = Context(qa);
            Assert.True(committedStep > 0 && FactorProof.Verify(seed, accepted) == committedStep);
            var replay = await Assert.ThrowsAsync<AccountException>(() =>
                new FactorProof(observed, keys, hasher).RequireTotp(b.TargetId, accepted, ct));
            Assert.Equal(AccountError.Unauthorized, replay.Error);
            Assert.True(FactorProof.Verify(seed, accepted) == committedStep);
            var factors = new FactorService(db, null!, proof, new PasskeySite(null, false));
            async Task RejectRecovery(string phrase, string material)
            {
                var error = await Assert.ThrowsAsync<AccountException>(() => factors.Recover(Handle, phrase, material, ct));
                Assert.Equal(AccountError.Unauthorized, error.Error);
            }
            await RejectRecovery(password + "x", recovery);
            await Unchanged(consumed: true);
            await RejectRecovery(password, AccessKeys.Create("rc_"));
            await Unchanged(consumed: true);
            await factors.Recover(Handle, password, recovery, ct);
            await Unchanged(consumed: true, recovered: true);
            await RejectRecovery(password, recovery);
            await Unchanged(consumed: true, recovered: true);
            Assert.True(await Read<bool>(app, ct, Ready));
        }
        finally { CryptographicOperations.ZeroMemory(seed); }
    }

    // Extends only the disposable fixture. No FK to a revocable factor.
    // XID scopes inserts to this transaction on this live cluster, never across restores.
    private const string Extension = """
        ALTER TABLE identity.installation_bootstrap_claim
            DROP CONSTRAINT installation_bootstrap_claim_state_check,
            ADD consumed_at timestamptz, ADD writing_xid xid8,
            ADD password_binding bytea, ADD factor_binding bytea,
            ADD CONSTRAINT ck_consumption CHECK (
                (state='pending' AND consumed_at IS NULL AND writing_xid IS NULL
                    AND password_binding IS NULL AND factor_binding IS NULL)
                OR (state='consumed' AND consumed_at IS NOT NULL AND writing_xid IS NOT NULL
                    AND consumed_at >= reserved_at AND consumed_at < expires_at
                    AND octet_length(password_binding) IS NOT DISTINCT FROM 32
                    AND octet_length(factor_binding) IS NOT DISTINCT FROM 32));
        CREATE POLICY consume ON identity.installation_bootstrap_claim FOR UPDATE TO craftos_identity_owner
            USING (state='pending') WITH CHECK (state='consumed' AND writing_xid=pg_current_xact_id());
        ALTER POLICY bootstrap_audit_append ON identity.installation_bootstrap_audit
            WITH CHECK (pg_trigger_depth()=1 AND EXISTS (
                SELECT FROM identity.installation_bootstrap_claim c
                WHERE c.claim_id=installation_bootstrap_audit.claim_id AND
                ((action='reserve' AND c.state='pending' AND occurred_at=c.reserved_at)
                 OR (action='consume' AND c.state='consumed' AND occurred_at=c.consumed_at
                    AND c.writing_xid=pg_current_xact_id()))));
        CREATE FUNCTION identity.consume_fixture() RETURNS trigger
        LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog AS $body$
        BEGIN
            IF TG_WHEN='BEFORE' THEN
                IF OLD.state <> 'pending' OR NEW.state IS DISTINCT FROM 'consumed'
                    OR (NEW.singleton,NEW.installation_id,NEW.claim_id,NEW.target_id,NEW.freshness_digest,
                        NEW.target_identity_digest,NEW.activation_digest,NEW.activated_at,NEW.expires_at,NEW.reserved_at)
                    IS DISTINCT FROM
                       (OLD.singleton,OLD.installation_id,OLD.claim_id,OLD.target_id,OLD.freshness_digest,
                        OLD.target_identity_digest,OLD.activation_digest,OLD.activated_at,OLD.expires_at,OLD.reserved_at)
                THEN RAISE EXCEPTION 'Invalid claim transition'; END IF;
                NEW.consumed_at := clock_timestamp();
                NEW.writing_xid := pg_current_xact_id();
                RETURN NEW;
            END IF;
            INSERT INTO identity.installation_bootstrap_audit VALUES
                (NEW.claim_id,'consume','local_operator',NEW.consumed_at);
            RETURN NULL;
        END $body$;
        REVOKE ALL ON FUNCTION identity.consume_fixture() FROM PUBLIC, craftos_host_runtime;
        CREATE TRIGGER bind_consumption BEFORE UPDATE ON identity.installation_bootstrap_claim
            FOR EACH ROW EXECUTE FUNCTION identity.consume_fixture();
        CREATE TRIGGER audit_consumption AFTER UPDATE ON identity.installation_bootstrap_claim
            FOR EACH ROW EXECUTE FUNCTION identity.consume_fixture();

        CREATE POLICY bootstrap_account ON identity.account FOR INSERT TO craftos_identity_owner
            WITH CHECK (enabled AND revision=1 AND theme='system' AND density='standard' AND EXISTS (
                SELECT FROM identity.installation_bootstrap_claim c WHERE c.target_id=account.id
                AND c.state='consumed' AND c.writing_xid=pg_current_xact_id()
                AND clock_timestamp() >= c.consumed_at AND clock_timestamp() < c.expires_at
                AND c.target_identity_digest=upper(encode(sha256(convert_to(
                    account.handle || chr(10) || account.display_name,'UTF8')),'hex'))));
        CREATE POLICY bootstrap_login ON identity.login_key FOR INSERT TO craftos_identity_owner
            WITH CHECK (revision=1 AND code_digest IS NULL AND activate_before IS NULL AND length(password_hash)>0
                AND EXISTS (SELECT FROM identity.installation_bootstrap_claim c WHERE c.target_id=login_key.user_id
                AND c.state='consumed' AND c.writing_xid=pg_current_xact_id()
                AND clock_timestamp() >= c.consumed_at AND clock_timestamp() < c.expires_at
                AND c.password_binding=sha256(convert_to(login_key.password_hash,'UTF8'))));
        CREATE POLICY bootstrap_factor ON identity.second_factor FOR INSERT TO craftos_identity_owner
            WITH CHECK (last_step>0 AND octet_length(protected_key)>0 AND recovery_digest ~ '^[0-9A-F]{64}$'
                AND EXISTS (SELECT FROM identity.installation_bootstrap_claim c WHERE c.target_id=second_factor.user_id
                AND c.state='consumed' AND c.writing_xid=pg_current_xact_id()
                AND clock_timestamp() >= c.consumed_at AND clock_timestamp() < c.expires_at
                AND c.factor_binding=sha256(second_factor.protected_key ||
                    convert_to(second_factor.recovery_digest,'UTF8') || int8send(second_factor.last_step))));
        """;
}
