using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

// QA-only synthetic relations and NOLOGIN roles; no product migration, runtime
// role, data, permission, endpoint, or application code is used or modified.
internal static class FeedbackActivationLockProbe
{
    private const string Prefix = "craftos.portal.feedback-lock.v1:";
    private static readonly Guid Tenant = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid Foreign = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static Guid Grant(int n) => Guid.Parse($"20000000-0000-0000-0000-{n:D12}");

    private static (int High, int Low) Key(Guid tenant, Guid grant)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(Prefix + tenant.ToString("N") + ":" + grant.ToString("N")));
        return (BinaryPrimitives.ReadInt32BigEndian(hash), BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(4)));
    }

    // Only fixed fixture identifiers are substituted into a static SQL policy.
    // SHA-256 and convert_to are PG18 core; no extension, added EXECUTE grant,
    // definer, role inheritance, or arbitrary query function.
    private static string Bytes(string tenant, string grant) =>
        $"pg_catalog.sha256(pg_catalog.convert_to('{Prefix}' || replace({tenant}::text,'-','') || ':' || replace({grant}::text,'-',''),'UTF8'))";
    private static string Word(string bytes, int offset) =>
        $"(get_byte({bytes},{offset})::bigint*16777216 + get_byte({bytes},{offset + 1})::bigint*65536 + get_byte({bytes},{offset + 2})::bigint*256 + get_byte({bytes},{offset + 3})::bigint)";
    private static string Held(string rel) => $"""
        EXISTS (SELECT FROM pg_catalog.pg_locks l
          CROSS JOIN LATERAL (SELECT {Bytes(rel + ".tenant_id", rel + ".grant_id")} AS bytes) h
          WHERE l.locktype='advisory' AND l.pid=pg_catalog.pg_backend_pid()
            AND l.database=(SELECT oid FROM pg_catalog.pg_database WHERE datname=current_database())
            AND l.objsubid=2 AND l.mode='ExclusiveLock' AND l.granted
            AND l.classid::bigint={Word("h.bytes", 0)} AND l.objid::bigint={Word("h.bytes", 4)})
        """;
    private static string Scope(string rel) => $"""
        {rel}.tenant_id=nullif(current_setting('craftos_probe.tenant',true),'')::uuid
        AND {rel}.grant_id=nullif(current_setting('craftos_probe.grant',true),'')::uuid
        AND {Held(rel)}
        """;

    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
    {
        await using var op = new NpgsqlConnection(connectionString);
        await op.OpenAsync(ct);
        Assert.Equal("180007", await Scalar(op, null, "SHOW server_version_num", ct));
        await Exec(op, null, """
            CREATE ROLE craftos_lock_probe_owner NOLOGIN;
            CREATE ROLE craftos_lock_probe_runtime NOLOGIN;
            CREATE SCHEMA lock_probe AUTHORIZATION craftos_lock_probe_owner;
            SET ROLE craftos_lock_probe_owner;
            CREATE TABLE lock_probe.gate(
                tenant_id uuid NOT NULL, grant_id uuid NOT NULL, active boolean NOT NULL,
                PRIMARY KEY(tenant_id,grant_id));
            CREATE TABLE lock_probe.rating(
                tenant_id uuid NOT NULL, grant_id uuid NOT NULL, score integer NOT NULL CHECK(score BETWEEN 1 AND 5),
                origin text NOT NULL CHECK(origin IN ('account-session','feedback-link')),
                recorded_at timestamptz NOT NULL,
                proof_score integer GENERATED ALWAYS AS (CASE WHEN origin='feedback-link' THEN score END) STORED,
                PRIMARY KEY(tenant_id,grant_id),
                UNIQUE(tenant_id,grant_id,origin,recorded_at,proof_score));
            CREATE TABLE lock_probe.receipt(
                tenant_id uuid NOT NULL, grant_id uuid NOT NULL, invitation_id uuid NOT NULL,
                outcome text NOT NULL, recorded_at timestamptz NOT NULL, score integer,
                rating_origin text GENERATED ALWAYS AS (CASE WHEN outcome='stars' THEN 'feedback-link'::text END) STORED,
                PRIMARY KEY(tenant_id,grant_id,invitation_id),
                UNIQUE(tenant_id,grant_id,rating_origin,recorded_at,score),
                CHECK((outcome='stars' AND score IS NOT NULL AND score BETWEEN 1 AND 5)
                   OR (outcome='skip' AND score IS NULL)),
                FOREIGN KEY(tenant_id,grant_id,rating_origin,recorded_at,score)
                    REFERENCES lock_probe.rating(tenant_id,grant_id,origin,recorded_at,proof_score)
                    ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED);
            ALTER TABLE lock_probe.rating ADD FOREIGN KEY(tenant_id,grant_id,origin,recorded_at,proof_score)
                REFERENCES lock_probe.receipt(tenant_id,grant_id,rating_origin,recorded_at,score)
                ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;
            GRANT USAGE ON SCHEMA lock_probe TO craftos_lock_probe_runtime;
            GRANT SELECT(active) ON lock_probe.gate TO craftos_lock_probe_runtime;
            GRANT INSERT(tenant_id,grant_id,score,origin,recorded_at) ON lock_probe.rating TO craftos_lock_probe_runtime;
            GRANT INSERT(tenant_id,grant_id,invitation_id,outcome,recorded_at,score) ON lock_probe.receipt TO craftos_lock_probe_runtime;
            ALTER TABLE lock_probe.gate ENABLE ROW LEVEL SECURITY;
            ALTER TABLE lock_probe.gate FORCE ROW LEVEL SECURITY;
            ALTER TABLE lock_probe.rating ENABLE ROW LEVEL SECURITY;
            ALTER TABLE lock_probe.rating FORCE ROW LEVEL SECURITY;
            ALTER TABLE lock_probe.receipt ENABLE ROW LEVEL SECURITY;
            ALTER TABLE lock_probe.receipt FORCE ROW LEVEL SECURITY;
            """, ct);
        await Exec(op, null, $"""
            CREATE POLICY exact_gate ON lock_probe.gate FOR SELECT TO craftos_lock_probe_runtime USING ({Scope("gate")});
            CREATE POLICY exact_rating ON lock_probe.rating FOR INSERT TO craftos_lock_probe_runtime
                WITH CHECK ({Scope("rating")} AND origin='feedback-link' AND EXISTS(SELECT active FROM lock_probe.gate WHERE active));
            CREATE POLICY exact_receipt ON lock_probe.receipt FOR INSERT TO craftos_lock_probe_runtime
                WITH CHECK ({Scope("receipt")} AND EXISTS(SELECT active FROM lock_probe.gate WHERE active));
            RESET ROLE;
            INSERT INTO lock_probe.gate
              SELECT '{Tenant}',('20000000-0000-0000-0000-'||lpad(n::text,12,'0'))::uuid,n<>9
              FROM generate_series(1,9) n;
            INSERT INTO lock_probe.gate VALUES('{Foreign}','{Grant(1)}',true);
            """, ct);

        // Physical rows exist; FORCE-RLS owner sees none with no policy.
        await Exec(op, null, "SET ROLE craftos_lock_probe_owner", ct);
        Assert.Equal(0L, await Scalar(op, null, "SELECT count(*) FROM lock_probe.gate", ct));
        await Exec(op, null, "RESET ROLE", ct);
        await using var runtime = new NpgsqlConnection(connectionString);
        await runtime.OpenAsync(ct);
        await Exec(runtime, null, "SET ROLE craftos_lock_probe_runtime", ct);
        Assert.Equal(true, await Scalar(runtime, null, """
            SELECT has_function_privilege(current_user,'pg_catalog.pg_advisory_xact_lock(integer,integer)','EXECUTE')
                AND NOT has_column_privilege(current_user,'lock_probe.gate','tenant_id','SELECT')
                AND NOT has_column_privilege(current_user,'lock_probe.gate','grant_id','SELECT')
                AND has_column_privilege(current_user,'lock_probe.gate','active','SELECT')
                AND NOT has_table_privilege(current_user,'lock_probe.gate','SELECT,UPDATE,INSERT,DELETE')
                AND NOT has_any_column_privilege(current_user,'lock_probe.gate','UPDATE,INSERT')
                AND NOT has_any_column_privilege(current_user,'lock_probe.rating','SELECT,UPDATE')
                AND NOT has_any_column_privilege(current_user,'lock_probe.receipt','SELECT,UPDATE')
            """, ct));
        var signs = new HashSet<(bool,bool)>();
        for (var n = 1; n <= 64; n++)
        {
            var key = Key(Tenant, Grant(n));
            signs.Add((key.High < 0, key.Low < 0));
            var sql = $"SELECT ARRAY[{Word(Bytes($"'{Tenant}'::uuid", $"'{Grant(n)}'::uuid"), 0)}, {Word(Bytes($"'{Tenant}'::uuid", $"'{Grant(n)}'::uuid"), 4)}]";
            var actual = Assert.IsType<long[]>(await Scalar(runtime, null, sql, ct));
            Assert.Equal(new[] {(long)unchecked((uint)key.High), (long)unchecked((uint)key.Low)}, actual);
        }
        Assert.Equal(4, signs.Count);

        await using (var tx = await runtime.BeginTransactionAsync(ct))
        {
            await SetScope(runtime, tx, Tenant, Grant(1), ct);
            Assert.Null(await Scalar(runtime, tx, "SELECT active FROM lock_probe.gate", ct));
            await Acquire(runtime, tx, Key(Tenant, Grant(2)), ct);
            Assert.Null(await Scalar(runtime, tx, "SELECT active FROM lock_probe.gate", ct));
            await Acquire(runtime, tx, Key(Tenant, Grant(1)), ct);
            Assert.Equal(true, await Scalar(runtime, tx, "SELECT active FROM lock_probe.gate", ct));
            await SetScope(runtime, tx, Foreign, Grant(1), ct);
            Assert.Null(await Scalar(runtime, tx, "SELECT active FROM lock_probe.gate", ct));
            // An already-trusted runtime role can set arbitrary GUCs and
            // acquire their exact lock. This is intentionally a limitation
            // control: the policy verifies scope/serialization, NOT independent
            // authentication or authorization of a malicious runtime.
            await Acquire(runtime, tx, Key(Foreign, Grant(1)), ct);
            Assert.Equal(true, await Scalar(runtime, tx, "SELECT active FROM lock_probe.gate", ct));
            await tx.CommitAsync(ct);
        }
        Assert.Equal(false, await HasLock(runtime, null, ct));
        await using (var tx = await runtime.BeginTransactionAsync(ct))
        {
            await SetScope(runtime, tx, Tenant, Grant(9), ct);
            await Acquire(runtime, tx, Key(Tenant, Grant(9)), ct);
            Assert.Equal(false, await Scalar(runtime, tx, "SELECT active FROM lock_probe.gate", ct));
            await tx.RollbackAsync(ct);
        }
        Assert.Equal(false, await HasLock(runtime, null, ct));
        await Denied(runtime, 1, "42501", "SELECT tenant_id FROM lock_probe.gate", ct);
        await Denied(runtime, 1, "42501", "SELECT * FROM lock_probe.gate", ct);
        await Denied(runtime, 1, "42501", Rating(1,4), ct, 0);
        await Denied(runtime, 1, "42501", Receipt(1,4), ct, 2);
        await Denied(runtime, 1, "42501", "SELECT active FROM lock_probe.gate FOR SHARE", ct);
        await Denied(runtime, 1, "42501", "UPDATE lock_probe.gate SET active=false", ct);
        await Denied(runtime, 1, "42501", "SELECT score FROM lock_probe.rating", ct);
        await Denied(runtime, 1, "42501", "SELECT score FROM lock_probe.receipt", ct);
        await Denied(runtime, 1, "42501", Rating(1, 4, "account-session"), ct);
        await Denied(runtime, 1, "42501", Rating(2, 4), ct); // wrong grant under held lock
        await Denied(runtime, 9, "42501", Rating(9, 4), ct); // inactive gate
        await Denied(runtime, 2, "23503", Rating(2, 4), ct); // missing receipt
        await Denied(runtime, 3, "23503", Receipt(3, 4), ct); // missing rating
        await Denied(runtime, 4, "23503", Receipt(4, 4) + Rating(4, 5), ct); // inconsistent score
        await Denied(runtime, 5, "23514", Receipt(5, 4, "skip"), ct);
        await Positive(runtime, 6, Receipt(6, 4) + Rating(6, 4), ct);
        await Positive(runtime, 7, Receipt(7, null, "skip"), ct);
        await Exec(op, null, Rating(8, 3, "account-session"), ct);
        await Denied(runtime, 8, "23505", Receipt(8, 5) + Rating(8, 5), ct);
        Assert.Equal(2L, await Scalar(op, null, "SELECT count(*) FROM lock_probe.rating", ct));
        Assert.Equal(2L, await Scalar(op, null, "SELECT count(*) FROM lock_probe.receipt", ct));
        Assert.Equal(true, await Scalar(op, null, """
            SELECT EXISTS(SELECT FROM lock_probe.rating WHERE origin='account-session' AND proof_score IS NULL)
               AND EXISTS(SELECT FROM lock_probe.rating r JOIN lock_probe.receipt c USING(tenant_id,grant_id)
                          WHERE r.origin='feedback-link' AND r.score=c.score AND r.proof_score=c.score)
               AND EXISTS(SELECT FROM lock_probe.receipt WHERE outcome='skip' AND score IS NULL AND rating_origin IS NULL)
            """, ct));

        await using var peer = new NpgsqlConnection(connectionString);
        await peer.OpenAsync(ct);
        await Exec(peer, null, "SET ROLE craftos_lock_probe_runtime", ct);
        await using (var first = await runtime.BeginTransactionAsync(ct))
        await using (var second = await peer.BeginTransactionAsync(ct))
        {
            await SetScope(runtime, first, Tenant, Grant(1), ct);
            await SetScope(peer, second, Tenant, Grant(1), ct);
            await Acquire(runtime, first, Key(Tenant, Grant(1)), ct);
            Assert.Equal(false, await TryAcquire(peer, second, Key(Tenant, Grant(1)), ct));
            Assert.Equal(true, await TryAcquire(peer, second, Key(Tenant, Grant(2)), ct));
            var wait = Acquire(peer, second, Key(Tenant, Grant(1)), ct);
            try
            {
                var blocked = false;
                for (var i = 0; i < 50 && !wait.IsCompleted; i++)
                {
                    if (Equals(await Scalar(op, null,
                        $"SELECT {runtime.ProcessID}=ANY(pg_catalog.pg_blocking_pids({peer.ProcessID}))", ct), true))
                    { blocked = true; break; }
                    await Task.Delay(50, ct);
                }
                Assert.True(blocked);
                Assert.False(wait.IsCompleted);
            }
            finally
            {
                await first.CommitAsync(ct);
                await wait.WaitAsync(TimeSpan.FromSeconds(10), ct);
            }
            Assert.Equal(true, await Scalar(peer, second, "SELECT active FROM lock_probe.gate", ct));
            await second.RollbackAsync(ct);
        }
        Assert.Equal(false, await HasLock(runtime, null, ct));
        Assert.Equal(false, await HasLock(peer, null, ct));

        // A catalog "held" predicate cannot distinguish session advisory locks
        // from transaction advisory locks. This deliberately demonstrates the
        // limitation in the disposable fixture, not an authorization claim.
        // Product code must exclusively acquire xact locks, and never leak a
        // session lock into pooled connections. The role itself remains trusted.
        var sessionKey = Key(Tenant, Grant(1));
        var sessionHeld = false;
        try
        {
            await using (var tx = await runtime.BeginTransactionAsync(ct))
            {
                await SetScope(runtime, tx, Tenant, Grant(1), ct);
                await using var take = new NpgsqlCommand("SELECT pg_catalog.pg_advisory_lock(@hi,@lo)", runtime, tx) { CommandTimeout = 12 };
                take.Parameters.AddWithValue("hi", sessionKey.High);
                take.Parameters.AddWithValue("lo", sessionKey.Low);
                await take.ExecuteNonQueryAsync(ct);
                sessionHeld = true;
                Assert.Equal(true, await Scalar(runtime, tx, "SELECT active FROM lock_probe.gate", ct));
                await tx.CommitAsync(ct);
            }
            Assert.Equal(true, await HasLock(runtime, null, ct)); // survives commit
            await using (var tx = await runtime.BeginTransactionAsync(ct))
            {
                await SetScope(runtime, tx, Tenant, Grant(1), ct);
                Assert.Equal(true, await Scalar(runtime, tx, "SELECT active FROM lock_probe.gate", ct));
                await tx.RollbackAsync(ct);
            }
            Assert.Equal(true, await HasLock(runtime, null, ct));
        }
        finally
        {
            if (sessionHeld)
            {
                await using var release = new NpgsqlCommand("SELECT pg_catalog.pg_advisory_unlock(@hi,@lo)", runtime) { CommandTimeout = 12 };
                release.Parameters.AddWithValue("hi", sessionKey.High);
                release.Parameters.AddWithValue("lo", sessionKey.Low);
                Assert.Equal(true, await release.ExecuteScalarAsync(CancellationToken.None));
            }
        }
        Assert.Equal(false, await HasLock(runtime, null, ct));

    }

    private static string Rating(int n, int score, string origin = "feedback-link") =>
        $"INSERT INTO lock_probe.rating(tenant_id,grant_id,score,origin,recorded_at) VALUES('{Tenant}','{Grant(n)}',{score},'{origin}','2026-01-02T00:00:00Z');";
    private static string Receipt(int n, int? score, string outcome = "stars") =>
        $"INSERT INTO lock_probe.receipt(tenant_id,grant_id,invitation_id,outcome,recorded_at,score) VALUES('{Tenant}','{Grant(n)}','{Grant(90+n)}','{outcome}','2026-01-02T00:00:00Z',{score?.ToString() ?? "NULL"});";

    private static async Task Denied(NpgsqlConnection c, int grant, string sqlstate, string sql, CancellationToken ct, int? lockGrant = null)
    {
        await using var tx = await c.BeginTransactionAsync(ct);
        await SetScope(c, tx, Tenant, Grant(grant), ct);
        if (lockGrant != 0) await Acquire(c, tx, Key(Tenant, Grant(lockGrant ?? grant)), ct);
        var ex = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await Exec(c, tx, sql, ct);
            await tx.CommitAsync(ct);
        });
        Assert.Equal(sqlstate, ex.SqlState);
    }
    private static async Task Positive(NpgsqlConnection c, int grant, string sql, CancellationToken ct)
    {
        await using var tx = await c.BeginTransactionAsync(ct);
        await SetScope(c, tx, Tenant, Grant(grant), ct);
        await Acquire(c, tx, Key(Tenant, Grant(grant)), ct);
        await Exec(c, tx, sql, ct);
        await tx.CommitAsync(ct);
    }
    private static async Task SetScope(NpgsqlConnection c, NpgsqlTransaction tx, Guid tenant, Guid grant, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT set_config('craftos_probe.tenant',@tenant,true),set_config('craftos_probe.grant',@grant,true)", c, tx);
        cmd.Parameters.AddWithValue("tenant", tenant.ToString());
        cmd.Parameters.AddWithValue("grant", grant.ToString());
        await cmd.ExecuteNonQueryAsync(ct);
    }
    private static async Task Acquire(NpgsqlConnection c, NpgsqlTransaction tx, (int High, int Low) key, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT pg_catalog.pg_advisory_xact_lock(@hi,@lo)", c, tx) { CommandTimeout = 12 };
        cmd.Parameters.AddWithValue("hi", key.High);
        cmd.Parameters.AddWithValue("lo", key.Low);
        await cmd.ExecuteNonQueryAsync(ct);
    }
    private static async Task<bool> TryAcquire(NpgsqlConnection c, NpgsqlTransaction tx, (int High, int Low) key, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT pg_catalog.pg_try_advisory_xact_lock(@hi,@lo)", c, tx);
        cmd.Parameters.AddWithValue("hi", key.High);
        cmd.Parameters.AddWithValue("lo", key.Low);
        return (bool)(await cmd.ExecuteScalarAsync(ct))!;
    }
    private static Task<object?> HasLock(NpgsqlConnection c, NpgsqlTransaction? tx, CancellationToken ct) =>
        Scalar(c, tx, "SELECT EXISTS(SELECT FROM pg_catalog.pg_locks WHERE locktype='advisory' AND pid=pg_backend_pid() AND granted)", ct);
    private static async Task Exec(NpgsqlConnection c, NpgsqlTransaction? tx, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, c, tx);
        await cmd.ExecuteNonQueryAsync(ct);
    }
    private static async Task<object?> Scalar(NpgsqlConnection c, NpgsqlTransaction? tx, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, c, tx);
        return await cmd.ExecuteScalarAsync(ct);
    }
}
