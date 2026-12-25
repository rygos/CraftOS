using CraftOS.CustomerPortal;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static class FeedbackLinkHistoryChecks
{
    // Disposable synthetic database only. Privileged fixture inserts prove
    // structural constraints, NOT a runtime issuance or redemption path.
    internal static async Task VerifyAsync(string connectionString, CancellationToken ct)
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
        await Exec(connection, Grants, ct);
        await Runtime(connection, """
            INSERT INTO portal.case_rating (tenant_id, grant_id, score, comment, submitted_at)
            VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000001',
                4,'synthetic original','2026-01-02T03:04:05Z')
            """, ct);
        await Exec(connection, "SET ROLE craftos_portal_owner", ct);
        await Exec(connection, """
            ALTER DEFAULT PRIVILEGES IN SCHEMA portal GRANT SELECT ON TABLES TO craftos_feedback_test_peer
            """, ct);
        await Denied("P0001", () => db.Database.MigrateAsync("20261225120000_FeedbackLinkHistory", ct));
        Assert.Equal(0L, await Count(connection, """
            SELECT count(*) FROM pg_catalog.pg_class WHERE relnamespace='portal'::regnamespace
              AND relname IN ('feedback_invitation','feedback_receipt','feedback_revocation')
            """, ct));
        await Exec(connection, """
            ALTER DEFAULT PRIVILEGES IN SCHEMA portal REVOKE SELECT ON TABLES FROM craftos_feedback_test_peer
            """, ct);
        await db.Database.MigrateAsync("20261225120000_FeedbackLinkHistory", ct);
        await db.Database.MigrateAsync("20261225120000_FeedbackLinkHistory", ct);
        await Exec(connection, "RESET ROLE", ct);

        Assert.Equal(1L, await Count(connection, """
            SELECT count(*) FROM portal.case_rating WHERE score=4 AND comment='synthetic original'
              AND submitted_at='2026-01-02T03:04:05Z' AND feedback_origin='account-session'
            """, ct));
        Assert.Equal(3L, await Count(connection, """
            SELECT count(*) FROM pg_catalog.pg_class c
            WHERE c.relnamespace='portal'::regnamespace
              AND c.relname IN ('feedback_invitation','feedback_receipt','feedback_revocation')
              AND c.relowner='craftos_portal_owner'::regrole AND c.relrowsecurity AND c.relforcerowsecurity
              AND NOT pg_catalog.has_any_column_privilege('craftos_host_runtime', c.oid,
                  'SELECT,INSERT,UPDATE,REFERENCES')
              AND NOT pg_catalog.has_table_privilege('craftos_host_runtime', c.oid,
                  'DELETE,TRUNCATE,TRIGGER,MAINTAIN')
              AND NOT EXISTS (SELECT FROM pg_catalog.pg_policy p WHERE p.polrelid=c.oid)
              AND NOT EXISTS (SELECT FROM pg_catalog.aclexplode(
                  CASE WHEN cardinality(c.relacl)>0 THEN c.relacl ELSE NULL::aclitem[] END) a
                  WHERE a.grantee<>c.relowner OR a.grantor<>c.relowner)
            """, ct));
        Assert.Equal(1L, await Count(connection, """
            SELECT count(*) FROM portal.case_rating
            """, ct));

        await Runtime(connection, """
            INSERT INTO portal.case_rating (tenant_id, grant_id, score, submitted_at)
            VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000002',
                3,'2026-01-03T03:04:05Z')
            """, ct);
        await Denied("42501", () => Runtime(connection, """
            INSERT INTO portal.case_rating (tenant_id,grant_id,score,submitted_at,feedback_origin)
            VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000003',
                5,'2026-01-03T03:04:05Z','feedback-link')
            """, ct));
        foreach (var table in new[] { "feedback_invitation", "feedback_receipt", "feedback_revocation" })
            await Denied("42501", () => Runtime(connection, "SELECT count(*) FROM portal." + table, ct));
        await Denied("42501", () => Runtime(connection, """
            UPDATE portal.case_rating SET feedback_origin='feedback-link'
            WHERE grant_id='20000000-0000-0000-0000-000000000001'
            """, ct));

        // Use the fixture's original PostgreSQL superuser solely to verify the
        // inert owner-only schema. Ordinary host access was denied above.
        await Exec(connection, Invitation("003", "003", "001", "001"), ct);
        await Denied("23505", () => Exec(connection, Invitation("003", "009", "001", "001"), ct));
        await Denied("23503", () => Exec(connection, Invitation("004", "004", "002", "001"), ct));
        await Exec(connection, Invitation("004", "004", "001", "001"), ct);
        await Exec(connection, Invitation("005", "005", "001", "001"), ct);

        // The orphan stars row is syntactically valid and the FK is deferred:
        // insertion must succeed, and precisely COMMIT must reject it.
        await using (var tx = await connection.BeginTransactionAsync(ct))
        {
            await Exec(connection, Receipt("003", "stars"), ct, tx);
            await Denied("23503", () => tx.CommitAsync(ct));
        }
        // Direct read on the same connection proves disposal/rollback did not
        // mask the server error or leave a receipt behind.
        Assert.Equal(0L, await Count(connection, "SELECT count(*) FROM portal.feedback_receipt", ct));
        await Denied("23514", () => Atomic(connection, LinkRating("003"), ct));
        await Denied("23514", () => Atomic(connection, Receipt("004", "skip") + LinkRating("004"), ct));
        await Atomic(connection, Receipt("004", "skip"), ct);
        await Denied("23505", () => Atomic(connection, Receipt("004", "skip"), ct));
        // A skip consumes only its link. The account channel remains unchanged.
        await Runtime(connection, """
            INSERT INTO portal.case_rating (tenant_id, grant_id, score, submitted_at)
            VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000004',
                2,'2026-01-04T03:04:05Z')
            """, ct);
        await Denied("23514", () => Exec(connection, Receipt("005", "skip", atExpiry: true), ct));
        await Exec(connection, """
            INSERT INTO portal.feedback_revocation (tenant_id,grant_id,invitation_id,issued_at,expires_at,
                revoked_by,revoker_membership_id,revoked_at)
            VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000003',
                '30000000-0000-0000-0000-000000000003','2026-01-02T00:00:00Z','2026-01-09T00:00:00Z',
                '80000000-0000-0000-0000-000000000001','90000000-0000-0000-0000-000000000001','2026-01-04T00:00:00Z')
            """, ct);
        Assert.Equal(0L, await Count(connection, """
            SELECT count(*) FROM portal.case_rating WHERE feedback_origin <> 'account-session'
            """, ct));
        Assert.Equal(1L, await Count(connection, """
            SELECT count(*) FROM portal.feedback_receipt WHERE outcome='skip'
            """, ct));
        Assert.Equal(1L, await Count(connection, """
            SELECT count(*) FROM portal.feedback_revocation
            """, ct));
        Assert.Equal(0L, await Count(connection, """
            SELECT count(*) FROM pg_catalog.pg_attribute
            WHERE attrelid='portal.case_rating'::regclass AND attnum>0 AND NOT attisdropped
              AND attname IN ('feedback_invitation_id','digest','fingerprint','invitation_id')
            """, ct));
        Assert.Equal(3L, await Count(connection, """
            SELECT count(*) FROM portal.case_rating WHERE feedback_origin='account-session'
            """, ct));
    }

    private const string Grants = """
        INSERT INTO portal.case_grant (tenant_id,id,customer_id,company_id,order_id,user_id,label,actor_id,occurred_at)
        SELECT '10000000-0000-0000-0000-000000000001',
            ('20000000-0000-0000-0000-00000000000'||n)::uuid,
            '40000000-0000-0000-0000-000000000001',
            '50000000-0000-0000-0000-000000000001',
            ('60000000-0000-0000-0000-00000000000'||n)::uuid,
            '70000000-0000-0000-0000-000000000001','synthetic',
            '80000000-0000-0000-0000-000000000001','2026-01-01T00:00:00Z'
        FROM generate_series(1,5) n
        """;

    // Inputs only fixed fixture literals from the calls above.
    private static string Invitation(string grant, string invitation, string company, string customer) => $"""
        INSERT INTO portal.feedback_invitation (tenant_id,grant_id,invitation_id,company_id,customer_id,order_id,
            issued_by,issuer_membership_id,issued_at,expires_at,digest)
        VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000{grant}',
            '30000000-0000-0000-0000-000000000{invitation}','50000000-0000-0000-0000-000000000{company}',
            '40000000-0000-0000-0000-000000000{customer}','60000000-0000-0000-0000-000000000{grant}',
            '80000000-0000-0000-0000-000000000001','90000000-0000-0000-0000-000000000001',
            '2026-01-02T00:00:00Z','2026-01-09T00:00:00Z',decode(repeat('0{invitation[^1]}',32),'hex'));
        """;

    private static string Receipt(string id, string outcome, bool atExpiry = false) => $"""
        INSERT INTO portal.feedback_receipt (tenant_id,grant_id,invitation_id,request_id,fingerprint,
            issued_at,expires_at,recorded_at,outcome)
        VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000{id}',
            '30000000-0000-0000-0000-000000000{id}','a0000000-0000-0000-0000-000000000{id}',
            decode(repeat('ab',32),'hex'),'2026-01-02T00:00:00Z','2026-01-09T00:00:00Z',
            '{(atExpiry ? "2026-01-09T00:00:00Z" : "2026-01-03T03:04:05Z")}','{outcome}');
        """;

    private static string LinkRating(string id) => $"""
        INSERT INTO portal.case_rating (tenant_id,grant_id,score,submitted_at,feedback_origin)
        VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000{id}',5,
            '2026-01-03T03:04:05Z','feedback-link');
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

    private static async Task<long> Count(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task Atomic(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        // Npgsql 10.0.4 DisposeAsync rolls back a pending transaction and
        // leaves an already completed transaction alone. Connection being
        // non-null does not mean RollbackAsync is still valid after COMMIT fails.
        await using var tx = await connection.BeginTransactionAsync(ct);
        await Exec(connection, sql, ct, tx);
        await tx.CommitAsync(ct);
    }

    private static async Task Runtime(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var tx = await connection.BeginTransactionAsync(ct);
        try
        {
            await Exec(connection, """
                SET LOCAL ROLE craftos_host_runtime;
                SELECT set_config('craftos.tenant_id','10000000-0000-0000-0000-000000000001',true),
                       set_config('craftos.actor_id','70000000-0000-0000-0000-000000000001',true),
                       set_config('craftos.portal','own',true)
                """, ct, tx);
            await Exec(connection, sql, ct, tx);
            await tx.CommitAsync(ct);
        }
        catch
        {
            if (tx.Connection is not null) await tx.RollbackAsync(ct);
            throw;
        }
    }
}
