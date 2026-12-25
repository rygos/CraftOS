using CraftOS.CustomerPortal;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static class FeedbackDerivedReleaseGateChecks
{
    private const string Old = "20261225120000_FeedbackLinkHistory";
    private const string Current = "20261226001000_FeedbackDerivedReleaseGate";

    // All roles and rows here exist only in the independently disposable test DB.
    // SET ROLE exercises the actual policies, not a TCP login or a feedback route.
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
            FROM generate_series(1,3) n;
            INSERT INTO portal.case_grant
              (tenant_id,id,customer_id,company_id,order_id,user_id,label,actor_id,occurred_at)
            VALUES ('10000000-0000-0000-0000-000000000002','20000000-0000-0000-0000-000000000001',
              '40000000-0000-0000-0000-000000000002','50000000-0000-0000-0000-000000000002',
              '60000000-0000-0000-0000-000000000001','70000000-0000-0000-0000-000000000001',
              'other synthetic','80000000-0000-0000-0000-000000000001','2026-01-01T00:00:00Z');
            """, ct);
        await Runtime(connection, """
            INSERT INTO portal.case_rating (tenant_id,grant_id,score,comment,submitted_at)
            VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000001',
              4,'synthetic original','2026-01-02T03:04:05Z')
            """, ct, mode: "own");
        await Exec(connection, "SET ROLE craftos_portal_owner", ct);
        await db.Database.MigrateAsync(Old, ct);
        await Exec(connection, "RESET ROLE", ct);

        if (populatedPredecessor is not null)
        {
            // Each independently fresh predecessor contains precisely the
            // targeted physical row(s), hidden from its FORCE-RLS owner.
            // ADD CHECK(false) must fail before any new schema or backfill.
            await Exec(connection, Invitation("003", "003"), ct);
            switch (populatedPredecessor)
            {
                case "invitation":
                    break;
                case "receipt":
                    await Exec(connection, """
                        INSERT INTO portal.feedback_receipt (tenant_id,grant_id,invitation_id,request_id,fingerprint,
                            issued_at,expires_at,recorded_at,outcome)
                        VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000003',
                            '30000000-0000-0000-0000-000000000003','a0000000-0000-0000-0000-000000000003',
                            decode(repeat('ab',32),'hex'),'2026-01-02T00:00:00Z','2026-01-09T00:00:00Z',
                            '2026-01-03T03:04:05Z','skip')
                        """, ct);
                    break;
                case "revocation":
                    await Exec(connection, """
                        INSERT INTO portal.feedback_revocation (tenant_id,grant_id,invitation_id,issued_at,expires_at,
                            revoked_by,revoker_membership_id,revoked_at)
                        VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000003',
                            '30000000-0000-0000-0000-000000000003','2026-01-02T00:00:00Z','2026-01-09T00:00:00Z',
                            '80000000-0000-0000-0000-000000000001','90000000-0000-0000-0000-000000000001',
                            '2026-01-04T00:00:00Z')
                        """, ct);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(populatedPredecessor));
            }
            await Exec(connection, "SET ROLE craftos_portal_owner", ct);
            Assert.Equal(0L, await Count(connection, "SELECT count(*) FROM portal.feedback_invitation", ct));
            Assert.Equal(0L, await Count(connection, "SELECT count(*) FROM portal.feedback_receipt", ct));
            Assert.Equal(0L, await Count(connection, "SELECT count(*) FROM portal.feedback_revocation", ct));
            var exception = await Record.ExceptionAsync(() => db.Database.MigrateAsync(Current, ct));
            Assert.NotNull(exception);
            var postgres = Assert.IsType<PostgresException>(exception.GetBaseException());
            Assert.Equal("23514", postgres.SqlState);
            Assert.Equal("portal", postgres.SchemaName);
            Assert.Equal("feedback_" + populatedPredecessor, postgres.TableName);
            Assert.Equal("ck_feedback_gate_predecessor_" + populatedPredecessor + "_empty", postgres.ConstraintName);
            await Exec(connection, "RESET ROLE", ct);
            await VerifyRolledBack(connection, ct);
            Assert.Equal(1L, await Count(connection, """
                SELECT count(*) FROM portal.feedback_invitation
                WHERE tenant_id='10000000-0000-0000-0000-000000000001'
                  AND grant_id='20000000-0000-0000-0000-000000000003'
                  AND invitation_id='30000000-0000-0000-0000-000000000003'
                  AND issued_at='2026-01-02T00:00:00Z' AND expires_at='2026-01-09T00:00:00Z'
                  AND digest=decode(repeat('03',32),'hex')
                """, ct));
            Assert.Equal(1L, await Count(connection, "SELECT count(*) FROM portal.feedback_invitation", ct));
            Assert.Equal(populatedPredecessor == "receipt" ? 1L : 0L,
                await Count(connection, "SELECT count(*) FROM portal.feedback_receipt", ct));
            Assert.Equal(populatedPredecessor == "receipt" ? 1L : 0L, await Count(connection, """
                SELECT count(*) FROM portal.feedback_receipt
                WHERE tenant_id='10000000-0000-0000-0000-000000000001'
                  AND grant_id='20000000-0000-0000-0000-000000000003'
                  AND invitation_id='30000000-0000-0000-0000-000000000003'
                  AND request_id='a0000000-0000-0000-0000-000000000003'
                  AND issued_at='2026-01-02T00:00:00Z' AND expires_at='2026-01-09T00:00:00Z'
                  AND recorded_at='2026-01-03T03:04:05Z' AND outcome='skip'
                  AND fingerprint=decode(repeat('ab',32),'hex') AND rating_origin IS NULL
                """, ct));
            Assert.Equal(populatedPredecessor == "revocation" ? 1L : 0L,
                await Count(connection, "SELECT count(*) FROM portal.feedback_revocation", ct));
            Assert.Equal(populatedPredecessor == "revocation" ? 1L : 0L, await Count(connection, """
                SELECT count(*) FROM portal.feedback_revocation
                WHERE tenant_id='10000000-0000-0000-0000-000000000001'
                  AND grant_id='20000000-0000-0000-0000-000000000003'
                  AND invitation_id='30000000-0000-0000-0000-000000000003'
                  AND issued_at='2026-01-02T00:00:00Z' AND expires_at='2026-01-09T00:00:00Z'
                  AND revoked_at='2026-01-04T00:00:00Z'
                  AND revoked_by='80000000-0000-0000-0000-000000000001'
                  AND revoker_membership_id='90000000-0000-0000-0000-000000000001'
                """, ct));
            await OriginalRating(connection, ct);
            Assert.Equal(1L, await Count(connection, "SELECT count(*) FROM portal.case_rating", ct));
            return;
        }

        Assert.Equal(0L, await Count(connection, """
            SELECT (SELECT count(*) FROM portal.feedback_invitation) +
                   (SELECT count(*) FROM portal.feedback_receipt) +
                   (SELECT count(*) FROM portal.feedback_revocation)
            """, ct));
        await Exec(connection, """
            SET ROLE craftos_portal_owner;
            ALTER DEFAULT PRIVILEGES IN SCHEMA portal GRANT SELECT ON TABLES TO craftos_feedback_test_peer;
            """, ct);
        await Denied("P0001", () => db.Database.MigrateAsync(Current, ct));
        await Exec(connection, "RESET ROLE", ct);
        await VerifyRolledBack(connection, ct);
        await Exec(connection, """
            SET ROLE craftos_portal_owner;
            ALTER DEFAULT PRIVILEGES IN SCHEMA portal REVOKE SELECT ON TABLES FROM craftos_feedback_test_peer;
            """, ct);
        await db.Database.MigrateAsync(Current, ct);
        await db.Database.MigrateAsync(Current, ct);
        Assert.Equal(new[] { "20261217041948_ReleasedCases", "20261217144052_OrderPost", Old, Current },
            (await db.Database.GetAppliedMigrationsAsync(ct)).ToArray());
        await Exec(connection, "RESET ROLE", ct);
        await OriginalRating(connection, ct);
        Assert.Equal(0L, await Count(connection, """
            SELECT (SELECT count(*) FROM portal.feedback_release_gate) +
                   (SELECT count(*) FROM portal.feedback_invitation) +
                   (SELECT count(*) FROM portal.feedback_receipt) +
                   (SELECT count(*) FROM portal.feedback_revocation)
            """, ct));
        await VerifyStructure(connection, ct);

        // Only the disposable PostgreSQL superuser creates gate/invitation rows
        // to exercise RI. Owner and runtime have no data policies on the gate.
        await Denied("23503", () => Exec(connection, Invitation("003", "003"), ct));
        await Denied("23503", () => Exec(connection, """
            INSERT INTO portal.feedback_release_gate VALUES
              ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000003',
               '50000000-0000-0000-0000-000000000002','40000000-0000-0000-0000-000000000001',
               '60000000-0000-0000-0000-000000000003',true)
            """, ct));
        await Exec(connection, """
            INSERT INTO portal.feedback_release_gate
            SELECT tenant_id,id,company_id,customer_id,order_id,feedback_release_active
            FROM portal.case_grant WHERE id='20000000-0000-0000-0000-000000000001';
            """, ct);
        await Exec(connection, Invitation("001", "001"), ct);
        foreach (var statement in new[]
        {
            "SELECT active FROM portal.feedback_release_gate",
            "UPDATE portal.feedback_release_gate SET active=false",
            "DELETE FROM portal.feedback_release_gate",
            """
                INSERT INTO portal.feedback_release_gate VALUES
                  ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000003',
                   '50000000-0000-0000-0000-000000000001','40000000-0000-0000-0000-000000000001',
                   '60000000-0000-0000-0000-000000000003',true)
                """,
            "UPDATE portal.case_grant SET feedback_release_active=DEFAULT"
        })
            await Denied("42501", () => Runtime(connection, statement, ct));
        await Exec(connection, "SET ROLE craftos_portal_owner", ct);
        Assert.Equal(0L, await Count(connection, "SELECT count(*) FROM portal.feedback_release_gate", ct));
        await Exec(connection, "RESET ROLE", ct);
        Assert.Equal(0L, await RuntimeCount(connection, "SELECT count(*) FROM portal.case_grant", ct, "feedback-redeem"));
        await Denied("42501", () => Runtime(connection, "SELECT active FROM portal.feedback_release_gate", ct, mode: "feedback-redeem"));

        // The real existing grant policies permit only the active->revoked
        // transition and the two revoke fields, with exact actor/tenant/company.
        const string revoke = """
            UPDATE portal.case_grant SET revoked_at='2026-01-03T00:00:00Z',
              revoked_by='80000000-0000-0000-0000-000000000001'
            WHERE id='20000000-0000-0000-0000-000000000001'
            """;
        Assert.Equal(0, await Runtime(connection, revoke + " AND tenant_id='10000000-0000-0000-0000-000000000002'", ct));
        Assert.Equal(1, await Runtime(connection, revoke, ct, commit: false));
        Assert.Equal(1L, await Count(connection, """
            SELECT count(*) FROM portal.feedback_release_gate
              WHERE tenant_id='10000000-0000-0000-0000-000000000001' AND active
            """, ct));
        Assert.Equal(1, await Runtime(connection, revoke, ct));
        Assert.Equal(0, await Runtime(connection, """
            UPDATE portal.case_grant SET revoked_at=NULL,revoked_by=NULL
            WHERE id='20000000-0000-0000-0000-000000000001'
            """, ct));
        Assert.Equal(1, await Runtime(connection, """
            UPDATE portal.case_grant SET revoked_at='2026-01-03T00:00:00Z',
              revoked_by='80000000-0000-0000-0000-000000000001'
            WHERE id='20000000-0000-0000-0000-000000000003'
            """, ct)); // No gate: old revoke still works.
        Assert.Equal(1L, await Count(connection, """
            SELECT count(*) FROM portal.case_grant g JOIN portal.feedback_release_gate k
              ON g.tenant_id=k.tenant_id AND g.id=k.grant_id AND g.company_id=k.company_id
              AND g.customer_id=k.customer_id AND g.order_id=k.order_id
              WHERE g.tenant_id='10000000-0000-0000-0000-000000000001'
                AND g.revoked_by='80000000-0000-0000-0000-000000000001'
                AND g.revoked_at='2026-01-03T00:00:00Z' AND NOT g.feedback_release_active AND NOT k.active
            """, ct));
        Assert.Equal(1L, await Count(connection, """
            SELECT count(*) FROM portal.feedback_release_gate
              WHERE tenant_id='10000000-0000-0000-0000-000000000002' AND active
            """, ct));
        Assert.Equal(2L, await Count(connection, "SELECT count(*) FROM portal.feedback_release_gate", ct));
        Assert.Equal(1L, await Count(connection, """
            SELECT count(*) FROM portal.feedback_invitation
              WHERE invitation_id='30000000-0000-0000-0000-000000000001'
                AND grant_id='20000000-0000-0000-0000-000000000001'
                AND issued_at='2026-01-02T00:00:00Z' AND expires_at='2026-01-09T00:00:00Z'
                AND digest=decode(repeat('01',32),'hex')
            """, ct));
        await Denied("23503", () => Exec(connection, """
            UPDATE portal.feedback_release_gate SET active=true
            WHERE tenant_id='10000000-0000-0000-0000-000000000001'
            """, ct));
        await Runtime(connection, """
            INSERT INTO portal.case_rating (tenant_id,grant_id,score,submitted_at)
            VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000002',
              3,'2026-01-04T00:00:00Z')
            """, ct, mode: "own");
        await OriginalRating(connection, ct);
        Assert.Equal(2L, await Count(connection, "SELECT count(*) FROM portal.case_rating WHERE feedback_origin='account-session'", ct));
        await VerifyStructure(connection, ct);
    }

    private static Task OriginalRating(NpgsqlConnection c, CancellationToken ct) => ExactCount(c, """
        SELECT count(*) FROM portal.case_rating WHERE score=4 AND comment='synthetic original'
          AND submitted_at='2026-01-02T03:04:05Z' AND feedback_origin='account-session'
        """, 1, ct);

    private static async Task VerifyRolledBack(NpgsqlConnection c, CancellationToken ct)
    {
        await ExactCount(c, """
            SELECT count(*) FROM pg_catalog.pg_class WHERE oid=to_regclass('portal.feedback_release_gate')
            """, 0, ct);
        await ExactCount(c, """
            SELECT count(*) FROM pg_catalog.pg_attribute
            WHERE attrelid='portal.case_grant'::regclass AND attnum>0 AND NOT attisdropped
              AND attname='feedback_release_active'
            """, 0, ct);
        await ExactCount(c, """
            SELECT count(*) FROM pg_catalog.pg_constraint
            WHERE conrelid='portal.feedback_invitation'::regclass AND conname='fk_feedback_invitation_gate'
            """, 0, ct);
        await ExactCount(c, """
            SELECT count(*) FROM portal.__ef_migrations_history
            WHERE "MigrationId"='20261226001000_FeedbackDerivedReleaseGate'
            """, 0, ct);
        await ExactCount(c, "SELECT count(*) FROM portal.__ef_migrations_history", 3, ct);
        await ExactCount(c, """
            SELECT count(*) FROM portal.__ef_migrations_history WHERE "MigrationId" IN
              ('20261217041948_ReleasedCases','20261217144052_OrderPost','20261225120000_FeedbackLinkHistory')
            """, 3, ct);
        await VerifyNoTemporaryChecks(c, ct);
    }

    private static Task VerifyNoTemporaryChecks(NpgsqlConnection c, CancellationToken ct) => ExactCount(c, """
        SELECT count(*) FROM pg_catalog.pg_constraint
        WHERE conrelid IN ('portal.feedback_invitation'::regclass,'portal.feedback_receipt'::regclass,'portal.feedback_revocation'::regclass)
          AND conname IN ('ck_feedback_gate_predecessor_invitation_empty','ck_feedback_gate_predecessor_receipt_empty',
                          'ck_feedback_gate_predecessor_revocation_empty')
        """, 0, ct);

    private static async Task VerifyStructure(NpgsqlConnection c, CancellationToken ct)
    {
        await VerifyNoTemporaryChecks(c, ct);
        await ExactCount(c, """
            SELECT count(*) FROM pg_catalog.pg_class x
            WHERE x.oid='portal.feedback_release_gate'::regclass AND x.relkind='r'
              AND x.relowner='craftos_portal_owner'::regrole AND x.relrowsecurity AND x.relforcerowsecurity
              AND NOT pg_catalog.has_any_column_privilege('craftos_host_runtime',x.oid,
                  'SELECT,INSERT,UPDATE,REFERENCES')
              AND NOT pg_catalog.has_table_privilege('craftos_host_runtime',x.oid,
                  'DELETE,TRUNCATE,TRIGGER,MAINTAIN')
              AND NOT EXISTS (SELECT FROM pg_catalog.pg_policy p WHERE p.polrelid=x.oid)
              AND NOT EXISTS (SELECT FROM pg_catalog.aclexplode(
                  CASE WHEN cardinality(x.relacl)>0 THEN x.relacl ELSE NULL::aclitem[] END) a
                  WHERE a.grantee<>x.relowner OR a.grantor<>x.relowner)
              AND NOT EXISTS (SELECT FROM pg_catalog.pg_attribute a
                  CROSS JOIN LATERAL pg_catalog.aclexplode(
                    CASE WHEN cardinality(a.attacl)>0 THEN a.attacl ELSE NULL::aclitem[] END) p
                  WHERE a.attrelid=x.oid AND a.attnum>0 AND NOT a.attisdropped
                    AND (p.grantee<>x.relowner OR p.grantor<>x.relowner))
            """, 1, ct);
        await ExactCount(c, """
            SELECT count(*) FROM pg_catalog.pg_attribute a
            JOIN pg_catalog.pg_attrdef d ON d.adrelid=a.attrelid AND d.adnum=a.attnum
            WHERE a.attrelid='portal.case_grant'::regclass AND a.attname='feedback_release_active'
              AND a.atttypid='boolean'::regtype AND a.attnotnull AND a.attgenerated='s'
              AND pg_catalog.pg_get_expr(d.adbin,d.adrelid)='(revoked_at IS NULL)'
            """, 1, ct);
        await ExactCount(c, """
            SELECT count(*) FROM pg_catalog.pg_attribute a
            WHERE a.attrelid='portal.feedback_release_gate'::regclass AND a.attnum>0 AND NOT a.attisdropped
              AND a.attnotnull AND NOT a.atthasdef AND a.attgenerated='' AND a.attidentity=''
              AND ((a.attname IN ('tenant_id','grant_id','company_id','customer_id','order_id')
                    AND a.atttypid='uuid'::regtype) OR (a.attname='active' AND a.atttypid='boolean'::regtype))
            """, 6, ct);
        await ExactCount(c, """
            SELECT count(*) FROM pg_catalog.pg_attribute
            WHERE attrelid='portal.feedback_release_gate'::regclass AND attnum>0 AND NOT attisdropped
            """, 6, ct);
        await ExactCount(c, """
            WITH expected(rel,name,cols,kind) AS (VALUES
               ('portal.case_grant'::regclass,'ak_feedback_release_active_scope',
                  ARRAY['tenant_id','id','company_id','customer_id','order_id','feedback_release_active'],'u'),
               ('portal.feedback_release_gate'::regclass,'feedback_release_gate_pkey',
                  ARRAY['tenant_id','grant_id','company_id','customer_id','order_id'],'p'))
            SELECT count(*) FROM expected e JOIN pg_catalog.pg_constraint k
              ON k.conrelid=e.rel AND k.conname=e.name AND k.contype::text=e.kind
              JOIN pg_catalog.pg_index i ON i.indexrelid=k.conindid
            WHERE k.convalidated AND k.conenforced AND NOT k.condeferrable
              AND i.indisvalid AND i.indisunique AND i.indexprs IS NULL AND i.indpred IS NULL
              AND (SELECT array_agg(a.attname::text ORDER BY u.ord)
                   FROM unnest(k.conkey) WITH ORDINALITY AS u(attnum,ord)
                   JOIN pg_catalog.pg_attribute a ON a.attrelid=k.conrelid AND a.attnum=u.attnum)=e.cols
            """, 2, ct);
        await ExactCount(c, """
            WITH expected(rel,name,target,cols,refs,update_action) AS (VALUES
              ('portal.feedback_release_gate'::regclass,'fk_feedback_gate_release',
                'portal.case_grant'::regclass,
                ARRAY['tenant_id','grant_id','company_id','customer_id','order_id','active'],
                ARRAY['tenant_id','id','company_id','customer_id','order_id','feedback_release_active'],'c'),
              ('portal.feedback_invitation'::regclass,'fk_feedback_invitation_gate',
                'portal.feedback_release_gate'::regclass,
                ARRAY['tenant_id','grant_id','company_id','customer_id','order_id'],
                ARRAY['tenant_id','grant_id','company_id','customer_id','order_id'],'a'))
            SELECT count(*) FROM expected e JOIN pg_catalog.pg_constraint k
              ON k.conrelid=e.rel AND k.conname=e.name AND k.confrelid=e.target
            WHERE k.contype='f' AND k.convalidated AND k.conenforced AND NOT k.condeferrable
              AND k.confupdtype::text=e.update_action AND k.confdeltype='r' AND k.confmatchtype='s'
              AND (SELECT array_agg(a.attname::text ORDER BY u.ord)
                   FROM unnest(k.conkey) WITH ORDINALITY AS u(attnum,ord)
                   JOIN pg_catalog.pg_attribute a ON a.attrelid=k.conrelid AND a.attnum=u.attnum)=e.cols
              AND (SELECT array_agg(a.attname::text ORDER BY u.ord)
                   FROM unnest(k.confkey) WITH ORDINALITY AS u(attnum,ord)
                   JOIN pg_catalog.pg_attribute a ON a.attrelid=k.confrelid AND a.attnum=u.attnum)=e.refs
              AND (SELECT count(*) FROM pg_catalog.pg_trigger t
                   WHERE t.tgconstraint=k.oid AND t.tgisinternal AND t.tgenabled='O')=4
              AND (SELECT count(*) FROM pg_catalog.pg_trigger t JOIN pg_catalog.pg_proc f ON f.oid=t.tgfoid
                   WHERE t.tgconstraint=k.oid AND t.tgrelid=k.confrelid AND t.tgisinternal AND t.tgenabled='O'
                     AND f.pronamespace='pg_catalog'::regnamespace
                     AND f.proname=CASE WHEN e.update_action='c' THEN 'RI_FKey_cascade_upd' ELSE 'RI_FKey_noaction_upd' END)=1
            """, 2, ct);
        await ExactCount(c, """
            SELECT count(*) FROM pg_catalog.pg_trigger t
            WHERE t.tgrelid='portal.feedback_release_gate'::regclass
              AND t.tgisinternal AND t.tgenabled='O'
              AND t.tgconstraint IN (SELECT oid FROM pg_catalog.pg_constraint
                WHERE (conrelid='portal.feedback_release_gate'::regclass AND conname='fk_feedback_gate_release')
                   OR (conrelid='portal.feedback_invitation'::regclass AND conname='fk_feedback_invitation_gate'))
            """, 4, ct);
        await ExactCount(c, """
            SELECT count(*) FROM pg_catalog.pg_trigger WHERE tgrelid='portal.feedback_release_gate'::regclass
            """, 4, ct);
        await ExactCount(c, """
            SELECT count(*) FROM pg_catalog.pg_policy p
            WHERE p.polrelid='portal.case_grant'::regclass
              AND p.polname IN ('tenant_scope','authorized_read','authorized_edit','assigned_lock','initial_case','revoke_case')
            """, 6, ct);
        await ExactCount(c, """
            SELECT count(*) FROM pg_catalog.pg_policy p WHERE p.polrelid='portal.case_grant'::regclass
            """, 6, ct);
        // Existing runtime/confirmation grant checker is unchanged, and the
        // added derived field does not confer any canonical update privilege.
        await ExactCount(c, "SELECT count(*) WHERE portal.runtime_grants_ok() AND portal.confirmation_grants_ok()", 1, ct);
    }

    private static string Invitation(string grant, string invitation) => $"""
        INSERT INTO portal.feedback_invitation (tenant_id,grant_id,invitation_id,company_id,customer_id,order_id,
            issued_by,issuer_membership_id,issued_at,expires_at,digest)
        VALUES ('10000000-0000-0000-0000-000000000001','20000000-0000-0000-0000-000000000{grant}',
            '30000000-0000-0000-0000-000000000{invitation}','50000000-0000-0000-0000-000000000001',
            '40000000-0000-0000-0000-000000000001','60000000-0000-0000-0000-000000000{grant}',
            '80000000-0000-0000-0000-000000000001','90000000-0000-0000-0000-000000000001',
            '2026-01-02T00:00:00Z','2026-01-09T00:00:00Z',decode(repeat('0{invitation[^1]}',32),'hex'))
        """;

    private static async Task Denied(string code, Func<Task> action)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(action);
        Assert.Equal(code, error.SqlState);
    }

    private static async Task<int> Exec(NpgsqlConnection c, string sql, CancellationToken ct, NpgsqlTransaction? tx = null)
    {
        await using var command = new NpgsqlCommand(sql, c, tx);
        return await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<long> Count(NpgsqlConnection c, string sql, CancellationToken ct, NpgsqlTransaction? tx = null)
    {
        await using var command = new NpgsqlCommand(sql, c, tx);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task ExactCount(NpgsqlConnection c, string sql, long expected, CancellationToken ct) =>
        Assert.Equal(expected, await Count(c, sql, ct));

    private static async Task Scope(NpgsqlConnection c, NpgsqlTransaction tx, string mode, CancellationToken ct)
    {
        await Exec(c, "SET LOCAL ROLE craftos_host_runtime", ct, tx);
        await using var command = new NpgsqlCommand("""
            SELECT set_config('craftos.tenant_id','10000000-0000-0000-0000-000000000001',true),
                   set_config('craftos.actor_id',@actor,true),
                   set_config('craftos.portal',@mode,true),
                   set_config('craftos.companies','50000000-0000-0000-0000-000000000001',true)
            """, c, tx);
        command.Parameters.AddWithValue("mode", mode);
        command.Parameters.AddWithValue("actor", mode == "own"
            ? "70000000-0000-0000-0000-000000000001"
            : mode == "manage" ? "80000000-0000-0000-0000-000000000001" : "");
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<int> Runtime(NpgsqlConnection c, string sql, CancellationToken ct, string mode = "manage", bool commit = true)
    {
        await using var tx = await c.BeginTransactionAsync(ct);
        await Scope(c, tx, mode, ct);
        var count = await Exec(c, sql, ct, tx);
        if (commit) await tx.CommitAsync(ct); else await tx.RollbackAsync(ct);
        return count;
    }

    private static async Task<long> RuntimeCount(NpgsqlConnection c, string sql, CancellationToken ct, string mode)
    {
        await using var tx = await c.BeginTransactionAsync(ct);
        await Scope(c, tx, mode, ct);
        return await Count(c, sql, ct, tx);
    }
}
