using CraftOS.CustomerPortal;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

// Synthetic-only native product migration/constraint fixtures. All writes to
// private tables use the disposable PostgreSQL operator, never runtime rights.
internal static class FeedbackInvitationRevisionChecks
{
    private const string Prior = "20261226001000_FeedbackDerivedReleaseGate";
    private const string Current = "20261226002000_FeedbackInvitationRevisions";
    private const string Tenant = "10000000-0000-0000-0000-000000000001";
    private const string Issued = "2026-01-02T00:00:00Z";
    private const string Replacement = "2026-01-03T00:00:00Z";
    private const string Responded = "2026-01-04T00:00:00Z";
    private const string Revoked = "2026-01-05T00:00:00Z";
    private static readonly string[] PrivateTables =
        ["feedback_release_gate", "feedback_invitation", "feedback_receipt", "feedback_revocation"];

    internal static async Task VerifyAsync(string connectionString, CancellationToken ct, string? populatedPredecessor)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await Exec(connection, """
            CREATE ROLE craftos_host_runtime NOLOGIN;
            CREATE ROLE craftos_portal_owner NOLOGIN;
            CREATE ROLE craftos_feedback_test_peer NOLOGIN;
            CREATE SCHEMA portal AUTHORIZATION craftos_portal_owner;
            GRANT USAGE ON SCHEMA portal TO craftos_host_runtime;
            SET ROLE craftos_portal_owner;
            """, ct);
        var options = new DbContextOptionsBuilder<CustomerPortalDbContext>();
        CustomerPortalDbContext.Configure(options, connection);
        await using var db = new CustomerPortalDbContext(options.Options);
        Assert.False(db.Database.HasPendingModelChanges());
        await db.Database.MigrateAsync("20261217144052_OrderPost", ct);
        await Exec(connection, "RESET ROLE", ct);
        await Exec(connection, """
            INSERT INTO portal.case_grant
              (tenant_id,id,customer_id,company_id,order_id,user_id,label,actor_id,occurred_at)
            SELECT '10000000-0000-0000-0000-000000000001',
              ('20000000-0000-0000-0000-00000000000'||n)::uuid,
              '40000000-0000-0000-0000-000000000001','50000000-0000-0000-0000-000000000001',
              ('60000000-0000-0000-0000-00000000000'||n)::uuid,
              '70000000-0000-0000-0000-000000000001','synthetic',
              '80000000-0000-0000-0000-000000000001','2026-01-01T00:00:00Z'
            FROM generate_series(1,8) n
            """, ct);
        await Runtime(connection, AccountRating(1), ct);
        await Exec(connection, "SET ROLE craftos_portal_owner", ct);
        await db.Database.MigrateAsync(Prior, ct);
        await Exec(connection, "RESET ROLE", ct);
        var originalRating = await Snapshot(connection, "case_rating", ct);
        var canonicalShape = await CanonicalShape(connection, ct);

        if (populatedPredecessor is not null)
        {
            // Actual prior migration data, inserted only by the disposable
            // operator. The owner sees zero rows under FORCE RLS.
            await Exec(connection, Gate(2), ct);
            if (populatedPredecessor != "gate")
                await Exec(connection, OldInvitation(2, 2), ct);
            if (populatedPredecessor == "receipt")
                await Exec(connection, Receipt(2, 2, 102, "skip"), ct);
            if (populatedPredecessor == "revocation")
                await Exec(connection, OldRevocation(2, 2), ct);
            var prior = await HistorySnapshot(connection, ct);
            await Exec(connection, "SET ROLE craftos_portal_owner", ct);
            foreach (var table in PrivateTables)
                Assert.Equal(0L, await Count(connection, "SELECT count(*) FROM portal." + table, ct));
            var exception = await Record.ExceptionAsync(() => db.Database.MigrateAsync(Current, ct));
            Assert.NotNull(exception);
            var postgres = Assert.IsType<PostgresException>(exception.GetBaseException());
            Assert.Equal("23514", postgres.SqlState);
            Assert.Equal("portal", postgres.SchemaName);
            Assert.Equal(populatedPredecessor == "gate" ? "feedback_release_gate" : "feedback_" + populatedPredecessor,
                postgres.TableName);
            Assert.Equal("ck_feedback_revision_prior_" + populatedPredecessor + "_empty", postgres.ConstraintName);
            await Exec(connection, "RESET ROLE", ct);
            await VerifyRolledBack(connection, ct);
            Assert.Equal(prior, await HistorySnapshot(connection, ct));
            Assert.Equal(originalRating, await Snapshot(connection, "case_rating", ct));
            Assert.Equal(canonicalShape, await CanonicalShape(connection, ct));
            return;
        }

        Assert.All(await HistorySnapshot(connection, ct), value => Assert.Equal("[]", value));
        await Exec(connection, """
            SET ROLE craftos_portal_owner;
            ALTER DEFAULT PRIVILEGES IN SCHEMA portal GRANT SELECT ON TABLES TO craftos_feedback_test_peer;
            """, ct);
        await Denied("P0001", () => db.Database.MigrateAsync(Current, ct));
        await Exec(connection, "RESET ROLE", ct);
        await VerifyRolledBack(connection, ct);
        Assert.All(await HistorySnapshot(connection, ct), value => Assert.Equal("[]", value));
        await Exec(connection, """
            SET ROLE craftos_portal_owner;
            ALTER DEFAULT PRIVILEGES IN SCHEMA portal REVOKE SELECT ON TABLES FROM craftos_feedback_test_peer;
            """, ct);
        await db.Database.MigrateAsync(Current, ct);
        await db.Database.MigrateAsync(Current, ct);
        Assert.Equal(new[]
        {
            "20261217041948_ReleasedCases", "20261217144052_OrderPost",
            "20261225120000_FeedbackLinkHistory", Prior, Current
        }, (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray());
        await Exec(connection, "RESET ROLE", ct);
        Assert.Equal(originalRating, await Snapshot(connection, "case_rating", ct));
        Assert.Equal(canonicalShape, await CanonicalShape(connection, ct));
        Assert.All(await HistorySnapshot(connection, ct), value => Assert.Equal("[]", value));
        Assert.Equal("[]", await Snapshot(connection, "feedback_terminal_claim", ct));
        await VerifyStructure(connection, ct);

        // Only the disposable PostgreSQL operator creates synthetic private
        // rows for constraint testing. These fixtures are not valid product
        // issuance, recovery inventory or customer link activation.
        for (var n = 2; n <= 8; ++n)
            await Exec(connection, Gate(n) + Invitation(n, n, 1, 100 + n), ct);

        foreach (var table in PrivateTables.Append("feedback_terminal_claim"))
        {
            await Denied("42501", () => Runtime(connection, "SELECT * FROM portal." + table, ct));
            await Denied("42501", () => Runtime(connection, "DELETE FROM portal." + table, ct));
            await Denied("42501", () => Runtime(connection, "TRUNCATE portal." + table, ct));
            await Denied("42501", () => Runtime(connection, "UPDATE portal." + table + " SET tenant_id=tenant_id", ct));
        }
        await Exec(connection, "SET ROLE craftos_portal_owner", ct);
        foreach (var table in PrivateTables.Append("feedback_terminal_claim"))
            Assert.Equal(0L, await Count(connection, "SELECT count(*) FROM portal." + table, ct));
        await Exec(connection, "RESET ROLE", ct);

        // Shape and reciprocal replacement must fail at statement or commit;
        // every failed transaction retains its original predecessor.
        await Denied("23514", () => Atomic(connection, Invitation(2, 20, 0, 120), ct));
        await Denied("23514", () => Atomic(connection, Invitation(2, 20, 1, 120, predecessor: 2), ct));
        await Denied("23505", () => Atomic(connection, Invitation(2, 20, 1, 120), ct));
        await Denied("23503", () => Atomic(connection, Invitation(2, 20, 3, 120, predecessor: 2, issued: Replacement), ct));
        await Denied("23503", () => Atomic(connection, Invitation(2, 20, 2, 120, predecessor: 3, issued: Replacement), ct));
        await Denied("23505", () => Atomic(connection, Invitation(2, 20, 2, 102, predecessor: 2, issued: Replacement), ct));
        await Denied("23505", () => Atomic(connection, Invitation(2, 20, 2, 120, predecessor: 2, issued: Replacement, digest: 3), ct));
        await Denied("23503", () => Atomic(connection, Invitation(2, 20, 2, 120, predecessor: 2, issued: Replacement), ct));
        await Denied("23503", () => Atomic(connection, Claim(2, 2, 1, "superseded", 120, Replacement, successor: 20), ct));
        await Denied("23503", () => Atomic(connection, Claim(2, 2, 1, "superseded", 120, Replacement, successor: 20) +
            Invitation(2, 20, 2, 121, predecessor: 2, issued: Replacement), ct));
        await Denied("23503", () => Atomic(connection, Claim(2, 2, 1, "superseded", 120, Replacement, successor: 20) +
            Invitation(2, 20, 2, 120, predecessor: 2, issued: Responded), ct));

        await Atomic(connection, Claim(2, 2, 1, "superseded", 120, Replacement, successor: 20) +
            Invitation(2, 20, 2, 120, predecessor: 2, issued: Replacement), ct);
        Assert.Equal(2L, await Count(connection, """
            SELECT count(*) FROM portal.feedback_invitation
            WHERE grant_id='20000000-0000-0000-0000-000000000002'
            """, ct));
        await Denied("23505", () => Atomic(connection, Claim(2, 2, 1, "skip", 220, Responded) +
            Receipt(2, 2, 220, "skip"), ct));
        await Denied("23505", () => Atomic(connection, Claim(2, 2, 1, "superseded", 121, Replacement, successor: 21), ct));
        await Denied("23503", () => Atomic(connection, Receipt(2, 20, 220, "skip", issued: Replacement), ct));
        await Denied("23503", () => Atomic(connection, Claim(2, 20, 2, "skip", 220, Responded, issued: Replacement), ct));
        await Denied("23503", () => Atomic(connection, Claim(2, 20, 2, "skip", 220, Responded, issued: Replacement) +
            Receipt(2, 20, 221, "skip", issued: Replacement), ct));
        await Atomic(connection, Claim(2, 20, 2, "skip", 220, Responded, issued: Replacement) +
            Receipt(2, 20, 220, "skip", issued: Replacement), ct);
        await Denied("23505", () => Atomic(connection, Claim(2, 20, 2, "superseded", 122, Revoked, issued: Replacement, successor: 22), ct));

        // A later explicit revoke annotation denies eventual replay, but does
        // not create a second terminal claim or destroy the original receipt.
        var skipped = await Snapshot(connection, "feedback_receipt", ct);
        await Denied("23514", () => Atomic(connection, Revocation(2, 20, 320, "skip", 220, Responded, Replacement, Replacement), ct));
        await Denied("23503", () => Atomic(connection, Revocation(2, 20, 320, "stars", 220, Responded, Revoked, Replacement), ct));
        await Atomic(connection, Revocation(2, 20, 320, "skip", 220, Responded, Revoked, Replacement), ct);
        Assert.Equal(skipped, await Snapshot(connection, "feedback_receipt", ct));
        await Runtime(connection, AccountRating(2), ct); // Existing account path remains valid after Skip.
        await Denied("23503", () => Atomic(connection, Revocation(3, 3, 303, "revoked", 303, Revoked, Revoked), ct));
        await Denied("23503", () => Atomic(connection, Claim(3, 3, 1, "revoked", 303, Revoked), ct));
        await Atomic(connection, Claim(3, 3, 1, "revoked", 303, Revoked) +
            Revocation(3, 3, 303, "revoked", 303, Revoked, Revoked), ct);
        await Denied("23505", () => Atomic(connection, Claim(3, 3, 1, "superseded", 123, Revoked, successor: 23), ct));
        await Denied("23505", () => Atomic(connection, Claim(3, 3, 1, "skip", 203, Responded) +
            Receipt(3, 3, 203, "skip"), ct));

        // A fully reciprocal stars claim/receipt still has no canonical link
        // rating target. The original deferred FK rejects the COMMIT.
        await Denied("23514", () => Exec(connection, """
            INSERT INTO portal.case_rating (tenant_id,grant_id,score,submitted_at,feedback_origin)
            VALUES ('10000000-0000-0000-0000-000000000001',
              '20000000-0000-0000-0000-000000000004',5,'2026-01-04T00:00:00Z','feedback-link')
            """, ct));
        await Denied("23514", () => Atomic(connection, Claim(4, 4, 1, "skip", 204, "2026-01-09T00:00:00Z"), ct));
        await Denied("23514", () => Atomic(connection, Claim(4, 4, 1, "unknown", 204, Responded), ct));
        await Denied("23514", () => Atomic(connection, Claim(4, 4, 1, "skip", 0, Responded), ct));
        var starFailure = await Assert.ThrowsAsync<PostgresException>(() =>
            Atomic(connection, Claim(4, 4, 1, "stars", 204, Responded) + Receipt(4, 4, 204, "stars"), ct));
        Assert.Equal("23503", starFailure.SqlState);
        Assert.Equal("fk_feedback_receipt_rating", starFailure.ConstraintName);
        Assert.Equal(0L, await Count(connection, """
            SELECT count(*) FROM portal.feedback_terminal_claim
            WHERE grant_id='20000000-0000-0000-0000-000000000004'
            """, ct));
        Assert.Equal(0L, await Count(connection, "SELECT count(*) FROM portal.case_rating WHERE feedback_origin <> 'account-session'", ct));

        // Separate genuine concurrent transactions on the same former open
        // invitation. The first is paused before commit; the other backend
        // must be blocked by it before the first commits.
        await ConcurrentSupersession(connection, connectionString, ct);
        Assert.Equal(canonicalShape, await CanonicalShape(connection, ct));
        Assert.Equal(2L, await Count(connection, "SELECT count(*) FROM portal.case_rating", ct));
        Assert.Equal(1L, await Count(connection, """
            SELECT count(*) FROM portal.case_rating WHERE grant_id='20000000-0000-0000-0000-000000000001'
              AND score=4 AND comment='synthetic original' AND submitted_at='2026-01-02T03:04:05Z'
              AND feedback_origin='account-session'
            """, ct));
    }

    private static async Task ConcurrentSupersession(NpgsqlConnection first, string connectionString, CancellationToken ct)
    {
        await using var second = new NpgsqlConnection(connectionString);
        await second.OpenAsync(ct);
        await using var winner = await first.BeginTransactionAsync(ct);
        await Exec(first, Claim(6, 6, 1, "superseded", 160, Replacement, successor: 60) +
            Invitation(6, 60, 2, 160, predecessor: 6, issued: Replacement), ct, winner);
        async Task Compete()
        {
            await Atomic(second, Claim(6, 6, 1, "superseded", 161, Replacement, successor: 61) +
                Invitation(6, 61, 2, 161, predecessor: 6, issued: Replacement), ct);
        }
        var loser = Record.ExceptionAsync(Compete);
        var blocked = false;
        try
        {
            for (var attempt = 0; attempt < 100 && !loser.IsCompleted; ++attempt)
            {
                // Both numeric PIDs originate from these exact disposable connections.
                if (await Count(first, $"SELECT count(*) FROM unnest(pg_blocking_pids({second.ProcessID})) p(pid) WHERE pid={first.ProcessID}",
                    ct, winner) == 1L)
                {
                    blocked = true;
                    break;
                }
                await Task.Delay(TimeSpan.FromMilliseconds(20), ct);
            }
            if (blocked) await winner.CommitAsync(ct);
            else await winner.RollbackAsync(ct);
        }
        finally
        {
            // Release the test-owned lock even if observation is interrupted.
            // Competing errors are captured by Record.ExceptionAsync.
            if (winner.Connection is not null)
                await winner.DisposeAsync();
        }
        var failure = await loser;
        Assert.True(blocked);
        Assert.Equal("23505", Assert.IsType<PostgresException>(failure).SqlState);
        Assert.Equal(1L, await Count(first, """
            SELECT count(*) FROM portal.feedback_terminal_claim
            WHERE grant_id='20000000-0000-0000-0000-000000000006'
              AND successor_invitation_id='30000000-0000-0000-0000-000000000060'
              AND request_id='a0000000-0000-0000-0000-000000000160'
            """, ct));
        Assert.Equal(2L, await Count(first, """
            SELECT count(*) FROM portal.feedback_invitation
            WHERE grant_id='20000000-0000-0000-0000-000000000006'
            """, ct));
    }

    private static async Task VerifyRolledBack(NpgsqlConnection connection, CancellationToken ct)
    {
        Assert.Equal(0L, await Count(connection, """
            SELECT count(*) FROM portal.__ef_migrations_history
            WHERE "MigrationId"='20261226002000_FeedbackInvitationRevisions'
            """, ct));
        Assert.Equal(0L, await Count(connection, """
            SELECT count(*) FROM pg_catalog.pg_class WHERE oid=to_regclass('portal.feedback_terminal_claim')
            """, ct));
        Assert.Equal(0L, await Count(connection, """
            SELECT count(*) FROM pg_catalog.pg_attribute
            WHERE attrelid='portal.feedback_invitation'::regclass
              AND attname IN ('revision','predecessor_invitation_id','issue_request_id') AND NOT attisdropped
            """, ct));
        Assert.Equal(1L, await Count(connection, """
            SELECT count(*) FROM pg_catalog.pg_constraint
            WHERE conrelid='portal.feedback_invitation'::regclass AND conname='uq_feedback_invitation_release'
            """, ct));
        Assert.Equal(0L, await Count(connection, """
            SELECT count(*) FROM pg_catalog.pg_constraint WHERE connamespace='portal'::regnamespace
              AND conname LIKE 'ck_feedback_revision_prior_%'
            """, ct));
    }

    private static async Task VerifyStructure(NpgsqlConnection connection, CancellationToken ct)
    {
        Assert.Equal(5L, await Count(connection, """
            SELECT count(*) FROM pg_catalog.pg_class c WHERE c.relnamespace='portal'::regnamespace
              AND c.relname IN ('feedback_release_gate','feedback_invitation','feedback_receipt',
                               'feedback_revocation','feedback_terminal_claim')
              AND c.relkind='r' AND c.relowner='craftos_portal_owner'::regrole AND c.relrowsecurity AND c.relforcerowsecurity
              AND NOT pg_catalog.has_any_column_privilege('craftos_host_runtime',c.oid,'SELECT,INSERT,UPDATE,REFERENCES')
              AND NOT pg_catalog.has_table_privilege('craftos_host_runtime',c.oid,'DELETE,TRUNCATE,TRIGGER,MAINTAIN')
              AND NOT EXISTS (SELECT FROM pg_catalog.pg_policy p WHERE p.polrelid=c.oid)
              AND NOT EXISTS (SELECT FROM pg_catalog.aclexplode(
                   CASE WHEN cardinality(c.relacl)>0 THEN c.relacl ELSE NULL::aclitem[] END) a
                   WHERE a.grantee<>c.relowner OR a.grantor<>c.relowner)
              AND NOT EXISTS (SELECT FROM pg_catalog.pg_attribute a CROSS JOIN LATERAL
                   pg_catalog.aclexplode(CASE WHEN cardinality(a.attacl)>0 THEN a.attacl ELSE NULL::aclitem[] END) x
                   WHERE a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped
                     AND (x.grantee<>c.relowner OR x.grantor<>c.relowner))
            """, ct));
        Assert.Equal(8L, await Count(connection, """
            WITH expected(name, source, target, cols, dest, deferred) AS (VALUES
              ('fk_feedback_invitation_predecessor','feedback_invitation','feedback_invitation',
                ARRAY['tenant_id','grant_id','predecessor_invitation_id','predecessor_revision'],
                ARRAY['tenant_id','grant_id','invitation_id','revision'],false),
              ('fk_feedback_terminal_invitation','feedback_terminal_claim','feedback_invitation',
                ARRAY['tenant_id','grant_id','invitation_id','revision','issued_at','expires_at'],
                ARRAY['tenant_id','grant_id','invitation_id','revision','issued_at','expires_at'],false),
              ('fk_feedback_terminal_successor','feedback_terminal_claim','feedback_invitation',
                ARRAY['tenant_id','grant_id','successor_invitation_id','successor_revision','invitation_id','revision','request_id','terminal_at'],
                ARRAY['tenant_id','grant_id','invitation_id','revision','predecessor_invitation_id','predecessor_revision','issue_request_id','issued_at'],true),
              ('fk_feedback_invitation_replacement','feedback_invitation','feedback_terminal_claim',
                ARRAY['tenant_id','grant_id','predecessor_invitation_id','predecessor_revision','predecessor_kind','invitation_id','revision','issue_request_id','issued_at'],
                ARRAY['tenant_id','grant_id','invitation_id','revision','kind','successor_invitation_id','successor_revision','request_id','terminal_at'],true),
              ('fk_feedback_receipt_terminal','feedback_receipt','feedback_terminal_claim',
                ARRAY['tenant_id','grant_id','invitation_id','outcome','request_id','recorded_at'],
                ARRAY['tenant_id','grant_id','invitation_id','kind','request_id','terminal_at'],true),
              ('fk_feedback_terminal_receipt','feedback_terminal_claim','feedback_receipt',
                ARRAY['tenant_id','grant_id','receipt_invitation_id','kind','request_id','terminal_at'],
                ARRAY['tenant_id','grant_id','invitation_id','outcome','request_id','recorded_at'],true),
              ('fk_feedback_revocation_terminal','feedback_revocation','feedback_terminal_claim',
                ARRAY['tenant_id','grant_id','invitation_id','claim_kind','claim_request_id','claim_at'],
                ARRAY['tenant_id','grant_id','invitation_id','kind','request_id','terminal_at'],true),
              ('fk_feedback_terminal_revocation','feedback_terminal_claim','feedback_revocation',
                ARRAY['tenant_id','grant_id','revocation_invitation_id','kind','request_id','terminal_at'],
                ARRAY['tenant_id','grant_id','invitation_id','claim_kind','claim_request_id','claim_at'],true))
            SELECT count(*) FROM expected e JOIN pg_catalog.pg_constraint k ON k.conname=e.name
              AND k.conrelid=to_regclass('portal.'||e.source) AND k.confrelid=to_regclass('portal.'||e.target)
            WHERE k.contype='f' AND k.convalidated AND k.conenforced AND k.conparentid=0
              AND k.condeferrable=e.deferred AND k.condeferred=e.deferred
              AND k.confupdtype='a' AND k.confdeltype='r' AND k.confmatchtype='s'
              AND ARRAY(SELECT a.attname::text FROM unnest(k.conkey) WITH ORDINALITY AS u(n,o)
                JOIN pg_catalog.pg_attribute a ON a.attrelid=k.conrelid AND a.attnum=u.n ORDER BY u.o)=e.cols
              AND ARRAY(SELECT a.attname::text FROM unnest(k.confkey) WITH ORDINALITY AS u(n,o)
                JOIN pg_catalog.pg_attribute a ON a.attrelid=k.confrelid AND a.attnum=u.n ORDER BY u.o)=e.dest
              AND (SELECT count(*) FROM pg_catalog.pg_trigger t
                   WHERE t.tgconstraint=k.oid AND t.tgisinternal AND t.tgenabled='O')=4
            """, ct));
        Assert.Equal(5L, await Count(connection, """
            SELECT count(*) FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_class c ON c.oid=a.attrelid
            WHERE c.relnamespace='portal'::regnamespace AND a.attnum>0 AND NOT a.attisdropped
              AND a.attgenerated='s'
              AND ((c.relname='feedback_invitation' AND a.attname IN ('predecessor_revision','predecessor_kind'))
                   OR (c.relname='feedback_terminal_claim' AND a.attname IN
                            ('successor_revision','receipt_invitation_id','revocation_invitation_id')))
            """, ct));
    }

    private static async Task<string[]> HistorySnapshot(NpgsqlConnection connection, CancellationToken ct)
    {
        var snapshots = new List<string>();
        foreach (var table in PrivateTables)
            snapshots.Add(await Snapshot(connection, table, ct));
        return snapshots.ToArray();
    }

    private static Task<string> Snapshot(NpgsqlConnection connection, string table, CancellationToken ct) =>
        Scalar(connection, $"SELECT coalesce(jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t))::text,'[]') FROM portal.{table} t", ct);

    private static Task<string> CanonicalShape(NpgsqlConnection connection, CancellationToken ct) =>
        Scalar(connection, """
            SELECT jsonb_build_array(
              (SELECT jsonb_agg(jsonb_build_array(a.attname,a.atttypid,a.attnotnull,a.attgenerated) ORDER BY a.attnum)
                FROM pg_catalog.pg_attribute a WHERE a.attrelid='portal.case_rating'::regclass AND a.attnum>0 AND NOT a.attisdropped),
              (SELECT jsonb_agg(jsonb_build_array(k.conname,pg_catalog.pg_get_constraintdef(k.oid)) ORDER BY k.conname)
                FROM pg_catalog.pg_constraint k WHERE k.conrelid='portal.case_rating'::regclass),
              (SELECT jsonb_agg(jsonb_build_array(p.polname,p.polcmd,p.polpermissive,p.polroles,
                        pg_catalog.pg_get_expr(p.polqual,p.polrelid),pg_catalog.pg_get_expr(p.polwithcheck,p.polrelid)) ORDER BY p.polname)
                FROM pg_catalog.pg_policy p WHERE p.polrelid='portal.case_rating'::regclass))::text
            """, ct);

    // Every interpolated input below is a bounded fixture constant or a
    // generated synthetic ID, never external or real data.
    private static string Grant(int n) => $"20000000-0000-0000-0000-000000000{n:000}";
    private static string Invite(int n) => $"30000000-0000-0000-0000-000000000{n:000}";
    private static string Request(int n) => n == 0 ? Guid.Empty.ToString() : $"a0000000-0000-0000-0000-000000000{n:000}";
    private static string Gate(int g) => $"""
        INSERT INTO portal.feedback_release_gate
        SELECT tenant_id,id,company_id,customer_id,order_id,feedback_release_active
        FROM portal.case_grant WHERE tenant_id='{Tenant}' AND id='{Grant(g)}';
        """;
    private static string AccountRating(int g) => $"""
        INSERT INTO portal.case_rating (tenant_id,grant_id,score,comment,submitted_at)
        VALUES ('{Tenant}','{Grant(g)}',4,'synthetic original','2026-01-02T03:04:05Z');
        """;
    private static string OldInvitation(int g, int id) => $"""
        INSERT INTO portal.feedback_invitation (tenant_id,grant_id,invitation_id,company_id,customer_id,order_id,
            issued_by,issuer_membership_id,issued_at,expires_at,digest)
        VALUES ('{Tenant}','{Grant(g)}','{Invite(id)}','50000000-0000-0000-0000-000000000001',
            '40000000-0000-0000-0000-000000000001','60000000-0000-0000-0000-000000000{g:000}',
            '80000000-0000-0000-0000-000000000001','90000000-0000-0000-0000-000000000001',
            '{Issued}'::timestamptz,'{Issued}'::timestamptz+interval '168 hours',decode(repeat('{id:x2}',32),'hex'));
        """;
    private static string Invitation(int g, int id, long revision, int request, int? predecessor = null,
        string issued = Issued, int? digest = null) => $"""
        INSERT INTO portal.feedback_invitation (tenant_id,grant_id,invitation_id,company_id,customer_id,order_id,
            issued_by,issuer_membership_id,issued_at,expires_at,digest,revision,issue_request_id,predecessor_invitation_id)
        VALUES ('{Tenant}','{Grant(g)}','{Invite(id)}','50000000-0000-0000-0000-000000000001',
            '40000000-0000-0000-0000-000000000001','60000000-0000-0000-0000-000000000{g:000}',
            '80000000-0000-0000-0000-000000000001','90000000-0000-0000-0000-000000000001',
            '{issued}'::timestamptz,'{issued}'::timestamptz+interval '168 hours',
            decode(repeat('{(digest ?? id):x2}',32),'hex'),{revision},'{Request(request)}',
            {(predecessor is int p ? "'" + Invite(p) + "'" : "NULL")});
        """;
    private static string Claim(int g, int id, long revision, string kind, int request, string at,
        string issued = Issued, int? successor = null) => $"""
        INSERT INTO portal.feedback_terminal_claim (tenant_id,grant_id,invitation_id,revision,issued_at,expires_at,
            kind,request_id,terminal_at,successor_invitation_id)
        VALUES ('{Tenant}','{Grant(g)}','{Invite(id)}',{revision},'{issued}'::timestamptz,
            '{issued}'::timestamptz+interval '168 hours','{kind}','{Request(request)}','{at}',
            {(successor is int s ? "'" + Invite(s) + "'" : "NULL")});
        """;
    private static string Receipt(int g, int id, int request, string outcome, string issued = Issued) => $"""
        INSERT INTO portal.feedback_receipt (tenant_id,grant_id,invitation_id,request_id,fingerprint,
            issued_at,expires_at,recorded_at,outcome)
        VALUES ('{Tenant}','{Grant(g)}','{Invite(id)}','{Request(request)}',decode(repeat('ab',32),'hex'),
            '{issued}'::timestamptz,'{issued}'::timestamptz+interval '168 hours','{Responded}','{outcome}');
        """;
    private static string OldRevocation(int g, int id) => $"""
        INSERT INTO portal.feedback_revocation (tenant_id,grant_id,invitation_id,issued_at,expires_at,
            revoked_by,revoker_membership_id,revoked_at)
        VALUES ('{Tenant}','{Grant(g)}','{Invite(id)}','{Issued}'::timestamptz,
            '{Issued}'::timestamptz+interval '168 hours','80000000-0000-0000-0000-000000000001',
            '90000000-0000-0000-0000-000000000001','{Revoked}');
        """;
    private static string Revocation(int g, int id, int request, string kind, int claimRequest,
        string claimAt, string revokedAt, string issued = Issued) => $"""
        INSERT INTO portal.feedback_revocation (tenant_id,grant_id,invitation_id,issued_at,expires_at,
            revoked_by,revoker_membership_id,revoked_at,request_id,claim_kind,claim_request_id,claim_at)
        VALUES ('{Tenant}','{Grant(g)}','{Invite(id)}','{issued}'::timestamptz,
            '{issued}'::timestamptz+interval '168 hours','80000000-0000-0000-0000-000000000001',
            '90000000-0000-0000-0000-000000000001','{revokedAt}','{Request(request)}','{kind}',
            '{Request(claimRequest)}','{claimAt}');
        """;

    private static async Task Denied(string code, Func<Task> action)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(action);
        Assert.Equal(code, error.SqlState);
    }
    private static async Task Exec(NpgsqlConnection connection, string sql, CancellationToken ct, NpgsqlTransaction? tx = null)
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        await command.ExecuteNonQueryAsync(ct);
    }
    private static async Task<long> Count(NpgsqlConnection connection, string sql, CancellationToken ct, NpgsqlTransaction? tx = null)
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }
    private static async Task<string> Scalar(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync(ct))!;
    }
    private static async Task Atomic(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var tx = await connection.BeginTransactionAsync(ct);
        await Exec(connection, sql, ct, tx);
        await tx.CommitAsync(ct);
    }
    private static async Task Runtime(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var tx = await connection.BeginTransactionAsync(ct);
        await Exec(connection, """
            SET LOCAL ROLE craftos_host_runtime;
            SELECT set_config('craftos.tenant_id','10000000-0000-0000-0000-000000000001',true),
                   set_config('craftos.actor_id','70000000-0000-0000-0000-000000000001',true),
                   set_config('craftos.portal','own',true)
            """, ct, tx);
        await Exec(connection, sql, ct, tx);
        await tx.CommitAsync(ct);
    }
}
