using System.Globalization;
using CraftOS.CustomerPortal;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static partial class FeedbackAccessChecks
{
    // Only synthetic fixture identifiers, integers and fixed SQL fragments
    // are interpolated below. Never use these helpers for application input.
    private static readonly string Issued = DateTime.UtcNow.AddMinutes(-30)
        .ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", CultureInfo.InvariantCulture);
    private static readonly string At = $"'{Issued}'::timestamptz";
    private static readonly string Expires = $"{At}+interval '168 hours'";
    private static readonly string Recorded = $"{At}+interval '1 minute'";

    private static string GateRow(int n, bool active = true) => $"""
        INSERT INTO portal.feedback_release_gate (tenant_id, grant_id, company_id, customer_id, order_id, active)
        VALUES ('{Tenant}','{Id(2, n)}','{Company}','{Customer}','{Id(6, n)}',{active});
        """;
    private static string InvitationRow(int n, int? successor = null) => $"""
        INSERT INTO portal.feedback_invitation
            (tenant_id,grant_id,invitation_id,company_id,customer_id,order_id,issued_by,issuer_membership_id,
             issued_at,expires_at,digest,revision,issue_request_id,predecessor_invitation_id)
        VALUES ('{Tenant}','{Id(2, n)}','{Id(3, successor ?? n)}','{Company}','{Customer}','{Id(6, n)}',
                '{Actor}','{Member}',{(successor.HasValue ? Recorded : At)},
                {(successor.HasValue ? Recorded : At)}+interval '168 hours',
                decode('{Convert.ToHexString(Digest(successor ?? n))}','hex'),{(successor.HasValue ? 2 : 1)},
                '{Id(successor.HasValue ? 12 : 11, n)}',{(successor.HasValue ? $"'{Id(3, n)}'" : "NULL")});
        """;
    private static string ClaimRow(int n, string kind, int? successor = null) => $"""
        INSERT INTO portal.feedback_terminal_claim
            (tenant_id, grant_id, invitation_id, revision, issued_at, expires_at, kind, request_id,
             terminal_at, successor_invitation_id)
        VALUES ('{Tenant}','{Id(2, n)}','{Id(3, n)}',1,{At},{Expires},'{kind}','{Id(12, n)}',
                {Recorded},{(successor.HasValue ? $"'{Id(3, successor.Value)}'" : "NULL")});
        """;
    private static string ReceiptRow(int n, string kind, int? score, bool prior = false) => $"""
        INSERT INTO portal.feedback_receipt (tenant_id,grant_id,invitation_id,request_id,fingerprint,
                                             issued_at,expires_at,recorded_at,outcome{(prior ? "" : ",score")})
        VALUES ('{Tenant}','{Id(2, n)}','{Id(3, n)}','{Id(12, n)}',decode(repeat('ab',32),'hex'),
                {At},{Expires},{Recorded},'{kind}'{(prior ? "" : "," + (score?.ToString() ?? "NULL"))});
        """;
    private static string RevocationRow(int n) => $"""
        INSERT INTO portal.feedback_revocation (tenant_id,grant_id,invitation_id,issued_at,expires_at,
            revoked_by,revoker_membership_id,revoked_at,request_id,claim_kind,claim_request_id,claim_at)
        VALUES ('{Tenant}','{Id(2, n)}','{Id(3, n)}',{At},{Expires},'{Actor}','{Member}',{Recorded},
                '{Id(12, n)}','revoked','{Id(12, n)}',{Recorded});
        """;
    private static string RatingRow(int n, int score = 4, string origin = "feedback-link",
        string comment = "NULL", string? time = null) => $"""
        INSERT INTO portal.case_rating (tenant_id,grant_id,score,comment,submitted_at,feedback_origin)
        VALUES ('{Tenant}','{Id(2, n)}',{score},{comment},{time ?? Recorded},'{origin}');
        """;
    private static string Account(int n) => RatingRow(n, 3, "account-session", "'synthetic original'");

    private const string Journal = """
        SELECT string_agg("MigrationId",',' ORDER BY "MigrationId") FROM portal.__ef_migrations_history
        """;
    private const string Original = """
        SELECT jsonb_agg(jsonb_build_array(tenant_id,grant_id,score,comment,submitted_at,feedback_origin)
                         ORDER BY tenant_id,grant_id)::text FROM portal.case_rating
        """;
    private const string History = """
        SELECT jsonb_build_array(
            (SELECT jsonb_agg(to_jsonb(g)) FROM portal.feedback_release_gate g),
            (SELECT jsonb_agg(jsonb_build_array(invitation_id,grant_id,revision,issue_request_id,issued_at,expires_at)
                              ORDER BY revision) FROM portal.feedback_invitation),
            (SELECT jsonb_agg(to_jsonb(t)) FROM portal.feedback_terminal_claim t),
            (SELECT jsonb_agg(to_jsonb(r)) FROM portal.feedback_receipt r),
            (SELECT jsonb_agg(to_jsonb(v)) FROM portal.feedback_revocation v))::text
        """;
    private const string AccountReads = """
        SELECT jsonb_agg(jsonb_build_array(polname,polcmd,polroles,polpermissive,pg_get_expr(polqual,polrelid))
                         ORDER BY polname)::text FROM pg_policy
        WHERE polrelid='portal.case_rating'::regclass AND polcmd IN ('*','r')
        """;

    internal static async Task Upgrade(string connection, CancellationToken ct, string? populated)
    {
        await using var op = new NpgsqlConnection(connection);
        await using var db = await Migrate(op, Prior, ct);
        await Seed(op, 1, ct);
        await Seed(op, 2, ct);
        await Atomic(op, $"""
            SET LOCAL ROLE craftos_host_runtime;
            SELECT set_config('craftos.tenant_id','{Tenant}',true), set_config('craftos.actor_id','{Recipient}',true),
                   set_config('craftos.portal','own',true);
            {Account(1)}
            """, ct);
        await Exec(op, $"UPDATE portal.case_grant SET revoked_by='{Actor}',revoked_at=clock_timestamp() WHERE id='{Id(2)}'", ct);
        var original = await Scalar(op, Original, ct);
        var originalPolicies = await Scalar(op, AccountReads, ct);
        var originalJournal = Assert.IsType<string>(await Scalar(op, Journal, ct));
        Assert.EndsWith(Prior, originalJournal);
        var roles = await Scalar(op, "SELECT count(*) FROM pg_roles", ct);
        var routines = await Scalar(op, "SELECT count(*) FROM pg_proc WHERE pronamespace='portal'::regnamespace", ct);

        if (populated is not null)
        {
            var tail = populated switch
            {
                "gate" or "invitation" => "",
                "terminal" => ClaimRow(2, "superseded", 3) + InvitationRow(2, 3),
                "receipt" => ClaimRow(2, "skip") + ReceiptRow(2, "skip", null, prior: true),
                "revocation" => ClaimRow(2, "revoked") + RevocationRow(2),
                _ => throw new ArgumentOutOfRangeException(nameof(populated))
            };
            await Atomic(op, GateRow(2) + (populated == "gate" ? "" : InvitationRow(2)) + tail, ct);
            var prior = await Scalar(op, History, ct);
            await Exec(op, "SET ROLE craftos_portal_owner", ct);
            Assert.Equal(0L, await Scalar(op, "SELECT count(*) FROM portal.feedback_release_gate", ct));
            // Catalog drift must fail BEFORE even the transient empty-table
            // checks would touch this physical row hidden by FORCE RLS.
            await Exec(op, "ALTER POLICY assigned_lock ON portal.case_grant WITH CHECK (true)", ct);
            await Reject("P0001", () => db.Database.MigrateAsync(Current, ct));
            await Exec(op, "ALTER POLICY assigned_lock ON portal.case_grant WITH CHECK (false)", ct);
            await Reject("23514", () => db.Database.MigrateAsync(Current, ct), $"ck_feedback_access_{populated}_empty");
            await Exec(op, "RESET ROLE", ct);
            Assert.Equal(prior, await Scalar(op, History, ct));
            Assert.Equal(original, await Scalar(op, Original, ct));
            Assert.Equal(originalJournal, await Scalar(op, Journal, ct));
            Assert.Equal(originalPolicies, await Scalar(op, AccountReads, ct));
            return;
        }

        await Exec(op, "SET ROLE craftos_portal_owner", ct);
        await RejectSubstitutedPredecessors(op, db, original, originalJournal, ct);
        foreach (var table in new[] { "case_grant", "case_rating" })
        {
            var originalScope = Assert.IsType<string>(await Scalar(op, $"""
                SELECT pg_get_expr(polqual,polrelid) FROM pg_policy
                WHERE polrelid='portal.{table}'::regclass AND polname='tenant_scope'
                """, ct));
            await Exec(op, $"ALTER POLICY tenant_scope ON portal.{table} USING (true)", ct);
            await Reject("P0001", () => db.Database.MigrateAsync(Current, ct));
            Assert.Equal(originalJournal, await Scalar(op, Journal, ct));
            Assert.Equal("true", await Scalar(op, $"""
                SELECT pg_get_expr(polqual,polrelid) FROM pg_policy
                WHERE polrelid='portal.{table}'::regclass AND polname='tenant_scope'
                """, ct));
            await Exec(op, $"ALTER POLICY tenant_scope ON portal.{table} USING ({originalScope})", ct);
        }
        foreach (var (drift, restore) in new[]
        {
            ("GRANT SELECT ON portal.feedback_invitation TO PUBLIC", "REVOKE SELECT ON portal.feedback_invitation FROM PUBLIC"),
            ("GRANT SELECT (digest) ON portal.feedback_invitation TO craftos_host_runtime",
                "REVOKE SELECT (digest) ON portal.feedback_invitation FROM craftos_host_runtime"),
            ("CREATE POLICY unexpected ON portal.feedback_revocation USING (true)",
                "DROP POLICY unexpected ON portal.feedback_revocation"),
            ("CREATE POLICY unexpected ON portal.case_rating FOR INSERT WITH CHECK (true)",
                "DROP POLICY unexpected ON portal.case_rating"),
            ("ALTER POLICY feedback_account_origin ON portal.case_rating WITH CHECK (true)",
                "ALTER POLICY feedback_account_origin ON portal.case_rating WITH CHECK (feedback_origin='account-session')"),
            ("RESET ROLE; ALTER TABLE portal.feedback_release_gate DISABLE TRIGGER ALL; SET ROLE craftos_portal_owner",
                "RESET ROLE; ALTER TABLE portal.feedback_release_gate ENABLE TRIGGER ALL; SET ROLE craftos_portal_owner"),
            ("ALTER TABLE portal.feedback_receipt NO FORCE ROW LEVEL SECURITY",
                "ALTER TABLE portal.feedback_receipt FORCE ROW LEVEL SECURITY")
        })
        {
            await Exec(op, drift, ct);
            await Reject("P0001", () => db.Database.MigrateAsync(Current, ct));
            Assert.Equal(originalJournal, await Scalar(op, Journal, ct));
            await Exec(op, restore, ct);
        }
        await db.Database.MigrateAsync(Current, ct);
        await db.Database.MigrateAsync(ct);
        await Exec(op, "RESET ROLE", ct);
        Assert.Equal(originalJournal + "," + Current, await Scalar(op, Journal, ct));
        Assert.Equal(original, await Scalar(op, Original, ct));
        Assert.Equal(originalPolicies, await Scalar(op, AccountReads, ct));
        Assert.Equal(roles, await Scalar(op, "SELECT count(*) FROM pg_roles", ct));
        Assert.Equal(routines, await Scalar(op, "SELECT count(*) FROM pg_proc WHERE pronamespace='portal'::regnamespace", ct));
        Assert.Equal(true, await Scalar(op, """
            SELECT portal.runtime_grants_ok() AND portal.confirmation_grants_ok()
               AND NOT EXISTS (SELECT FROM pg_proc WHERE pronamespace='portal'::regnamespace AND prosecdef)
               AND (SELECT feedback_link_origin IS NULL AND feedback_link_score IS NULL FROM portal.case_rating)
               AND (SELECT pg_get_constraintdef(oid)='PRIMARY KEY (tenant_id, grant_id)' FROM pg_constraint
                    WHERE conrelid='portal.case_rating'::regclass AND conname='pk_case_rating')
               AND (SELECT string_agg(attname,',' ORDER BY attnum) FROM pg_attribute
                    WHERE attrelid='portal.case_rating'::regclass AND attnum>0 AND NOT attisdropped)
                    ='tenant_id,grant_id,score,comment,submitted_at,feedback_origin,feedback_link_origin,feedback_link_score'
               AND (SELECT count(*)=2 FROM pg_attribute WHERE attrelid='portal.case_rating'::regclass
                    AND attname IN ('feedback_link_origin','feedback_link_score') AND attgenerated='s' AND NOT attnotnull)
               AND (SELECT count(*)=2 FROM pg_constraint
                    WHERE conname IN ('fk_feedback_receipt_score','fk_rating_feedback_receipt')
                      AND contype='f' AND condeferrable AND condeferred AND convalidated AND conenforced
                      AND confdeltype='r' AND confupdtype='a' AND confmatchtype='s'
                      AND cardinality(conkey)=5 AND cardinality(confkey)=5)
            """, ct));
        await Privileges(op, ct);
        await using var runtime = await Runtime(connection, ct);
        var account = new Access { SessionUser = Recipient }.Service(runtime, new FeedbackLinkProcess(TimeProvider.System));
        await account.Rate(Tenant, Scope(2).GrantId, new(5, "retained account"), ct);
        Assert.Equal(2L, await Scalar(op, "SELECT count(*) FROM portal.case_rating WHERE feedback_origin='account-session'", ct));
    }

    private static async Task RejectSubstitutedPredecessors(NpgsqlConnection op, CustomerPortalDbContext db,
        object? original, string originalJournal, CancellationToken ct)
    {
        // Replace a single FK without changing its name, action, count or
        // number of enabled internal triggers. All three columns are UUIDs.
        const string replace = """
            ALTER TABLE portal.feedback_invitation
                DROP CONSTRAINT fk_feedback_invitation_gate,
                ADD CONSTRAINT fk_feedback_invitation_gate FOREIGN KEY
            """;
        const string scope = "(tenant_id, grant_id, company_id, customer_id, order_id)";
        const string swapped = "(tenant_id, grant_id, company_id, order_id, customer_id)";
        const string gate = " REFERENCES portal.feedback_release_gate";
        const string restore = replace + scope + gate + scope + " ON DELETE RESTRICT";
        const string external = scope + " REFERENCES feedback_peer.feedback_release_gate" + scope;
        // Identical relation name, key shape, columns and actions. Only the
        // target schema differs. No rights are added to the runtime role.
        await Exec(op, """
            RESET ROLE;
            CREATE SCHEMA feedback_peer AUTHORIZATION craftos_portal_owner;
            SET ROLE craftos_portal_owner;
            CREATE TABLE feedback_peer.feedback_release_gate (LIKE portal.feedback_release_gate INCLUDING ALL);
            """, ct);
        foreach (var substitution in new[]
        {
            external,
            swapped + gate + scope,
            scope + gate + swapped,
            scope + " REFERENCES portal.case_grant(tenant_id, id, company_id, customer_id, order_id)"
        })
        {
            await Exec(op, replace + substitution + " ON DELETE RESTRICT", ct);
            if (substitution == external)
                Assert.Equal(true, await Scalar(op, """
                    SELECT confrelid='feedback_peer.feedback_release_gate'::regclass
                        AND NOT condeferrable AND NOT condeferred AND confmatchtype='s'
                        AND cardinality(conkey)=5 AND cardinality(confkey)=5
                    FROM pg_constraint WHERE conrelid='portal.feedback_invitation'::regclass
                      AND conname='fk_feedback_invitation_gate'
                    """, ct));
            Assert.Equal(14L, await Scalar(op, """
                SELECT count(*) FROM pg_constraint k
                WHERE connamespace='portal'::regnamespace AND conrelid::regclass::text LIKE 'portal.feedback_%'
                  AND contype='f' AND convalidated AND conenforced AND confdeltype='r'
                  AND confupdtype=CASE WHEN conname='fk_feedback_gate_release' THEN 'c' ELSE 'a' END
                  AND 4=(SELECT count(*) FROM pg_trigger t WHERE t.tgconstraint=k.oid AND t.tgisinternal AND t.tgenabled='O')
                """, ct));
            await Unchanged();
            await Exec(op, restore, ct);
        }

        await Exec(op, "DROP TABLE feedback_peer.feedback_release_gate; DROP SCHEMA feedback_peer RESTRICT", ct);

        // A substituted function must be rejected by definition, before
        // either the F2 predicate or the role preflight can execute its body.
        var routine = Assert.IsType<string>(await Scalar(op,
            "SELECT pg_get_functiondef('portal.runtime_grants_ok()'::regprocedure)", ct));
        await Exec(op, """
            CREATE OR REPLACE FUNCTION portal.runtime_grants_ok() RETURNS boolean
            LANGUAGE sql STABLE SECURITY INVOKER SET search_path = pg_catalog RETURN 1/0 = 0
            """, ct);
        await Unchanged();
        await Exec(op, routine, ct);

        const string toggle = "ALTER TABLE portal.feedback_invitation ALTER CONSTRAINT fk_feedback_invitation_gate ";
        const string digest = """
            ALTER TABLE portal.feedback_invitation DROP CONSTRAINT ck_feedback_invitation_digest,
                ADD CONSTRAINT ck_feedback_invitation_digest CHECK
            """;
        const string generated = "ALTER TABLE portal.feedback_receipt ALTER COLUMN rating_origin SET EXPRESSION AS ";
        const string restoreMembership = "RESET ROLE; GRANT craftos_portal_owner TO craftos_host_migrator " +
            "WITH INHERIT FALSE, SET TRUE, ADMIN FALSE; SET ROLE craftos_portal_owner";
        const string journalDrift = "20261226003000_Unreviewed";
        foreach (var (drift, undo) in new[]
        {
            (generated + "(CASE WHEN outcome='skip' THEN 'feedback-link' END)",
                generated + "(CASE WHEN outcome='stars' THEN 'feedback-link' END)"),
            (toggle + "DEFERRABLE INITIALLY DEFERRED", toggle + "NOT DEFERRABLE"),
            (digest + "(octet_length(digest) > 0)", digest + "(octet_length(digest) = 32)"),
            ("ALTER INDEX portal.uq_feedback_invitation_digest RENAME TO substituted_digest",
                "ALTER INDEX portal.substituted_digest RENAME TO uq_feedback_invitation_digest"),
            ("ALTER POLICY authorized_edit ON portal.case_grant USING (true)",
                "ALTER POLICY authorized_edit ON portal.case_grant USING (current_setting('craftos.portal',true)='manage')"),
            ("ALTER POLICY authorized_edit ON portal.case_rating USING (true)",
                "ALTER POLICY authorized_edit ON portal.case_rating USING (current_setting('craftos.portal',true)='own')"),
            ("ALTER POLICY assigned_lock ON portal.case_grant WITH CHECK (true)",
                "ALTER POLICY assigned_lock ON portal.case_grant WITH CHECK (false)"),
            ("ALTER POLICY revoke_case ON portal.case_grant WITH CHECK (true)",
                "ALTER POLICY revoke_case ON portal.case_grant WITH CHECK " +
                "(revoked_at IS NOT NULL AND revoked_by=nullif(current_setting('craftos.actor_id',true),'')::uuid)"),
            ("ALTER POLICY authorized_read ON portal.order_confirmation USING (true)",
                "ALTER POLICY authorized_read ON portal.order_confirmation USING (current_setting('craftos.portal',true) IN ('manage','own'))"),
            ("ALTER FUNCTION portal.confirmation_grants_ok() VOLATILE", "ALTER FUNCTION portal.confirmation_grants_ok() STABLE"),
            ("RESET ROLE; REVOKE craftos_portal_owner FROM craftos_host_migrator; SET ROLE craftos_portal_owner",
                restoreMembership),
            ("RESET ROLE; GRANT craftos_portal_owner TO craftos_host_migrator WITH INHERIT FALSE, SET FALSE, " +
                "ADMIN FALSE; SET ROLE craftos_portal_owner", restoreMembership),
            ("RESET ROLE; ALTER ROLE craftos_host_migrator NOLOGIN; SET ROLE craftos_portal_owner",
                "RESET ROLE; ALTER ROLE craftos_host_migrator LOGIN; SET ROLE craftos_portal_owner"),
            ("RESET ROLE; ALTER ROLE craftos_host_runtime NOLOGIN; SET ROLE craftos_portal_owner",
                "RESET ROLE; ALTER ROLE craftos_host_runtime LOGIN; SET ROLE craftos_portal_owner"),
            ("RESET ROLE; ALTER ROLE craftos_host_runtime INHERIT; SET ROLE craftos_portal_owner",
                "RESET ROLE; ALTER ROLE craftos_host_runtime NOINHERIT; SET ROLE craftos_portal_owner"),
            ($"INSERT INTO portal.__ef_migrations_history VALUES ('{journalDrift}','10.0.16')",
                $"DELETE FROM portal.__ef_migrations_history WHERE \"MigrationId\"='{journalDrift}'")
        })
        {
            await Exec(op, drift, ct);
            await Unchanged();
            await Exec(op, undo, ct);
            Assert.Equal(originalJournal, await Scalar(op, Journal, ct));
        }

        async Task Unchanged()
        {
            var journal = await Scalar(op, Journal, ct);
            await Reject("P0001", () => db.Database.MigrateAsync(Current, ct));
            Assert.Equal(journal, await Scalar(op, Journal, ct));
            Assert.Equal(true, await Scalar(op, """
                SELECT NOT EXISTS (SELECT FROM pg_attribute WHERE attrelid='portal.feedback_receipt'::regclass
                    AND attname='score' AND NOT attisdropped)
                  AND NOT has_any_column_privilege('craftos_host_runtime','portal.feedback_invitation','SELECT,INSERT')
                """, ct));
            await Exec(op, "RESET ROLE", ct);
            Assert.Equal(original, await Scalar(op, Original, ct));
            await Exec(op, "SET ROLE craftos_portal_owner", ct);
        }
    }

    private static async Task Privileges(NpgsqlConnection op, CancellationToken ct)
    {
        foreach (var (table, read, write) in new[]
        {
            ("feedback_release_gate", "active", "tenant_id,grant_id,company_id,customer_id,order_id,active"),
            ("feedback_invitation", "invitation_id,issued_at,expires_at,revision",
                "tenant_id,grant_id,invitation_id,company_id,customer_id,order_id,issued_by,issuer_membership_id," +
                "issued_at,expires_at,digest,revision,issue_request_id,predecessor_invitation_id"),
            ("feedback_terminal_claim", "kind,request_id,terminal_at",
                "tenant_id,grant_id,invitation_id,revision,issued_at,expires_at,kind,request_id,terminal_at,successor_invitation_id"),
            ("feedback_receipt", "request_id,fingerprint,recorded_at,outcome,score",
                "tenant_id,grant_id,invitation_id,request_id,fingerprint,issued_at,expires_at,recorded_at,outcome,score"),
            ("feedback_revocation", "revoked_at",
                "tenant_id,grant_id,invitation_id,issued_at,expires_at,revoked_by,revoker_membership_id,revoked_at," +
                "request_id,claim_kind,claim_request_id,claim_at")
        })
        {
            Assert.Equal(true, await Scalar(op, $"""
                SELECT c.relowner='craftos_portal_owner'::regrole AND c.relrowsecurity AND c.relforcerowsecurity
                  AND NOT has_table_privilege('craftos_host_runtime',c.oid,
                      'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER,MAINTAIN')
                  AND NOT has_any_column_privilege('craftos_host_runtime',c.oid,
                      'UPDATE,REFERENCES,SELECT WITH GRANT OPTION,INSERT WITH GRANT OPTION')
                  AND NOT EXISTS (SELECT FROM aclexplode(c.relacl) x WHERE x.grantee<>c.relowner OR x.grantor<>c.relowner)
                  AND NOT EXISTS (SELECT FROM pg_attribute a, LATERAL aclexplode(a.attacl) x
                      WHERE a.attrelid=c.oid AND (x.grantee<>'craftos_host_runtime'::regrole
                            OR x.grantor<>c.relowner OR x.is_grantable OR x.privilege_type NOT IN ('SELECT','INSERT')))
                  AND (SELECT count(*)=2 AND count(*) FILTER (WHERE polcmd='r')=1
                       AND count(*) FILTER (WHERE polcmd='a')=1 AND bool_and(polroles=ARRAY['craftos_host_runtime'::regrole::oid])
                       FROM pg_policy WHERE polrelid=c.oid)
                FROM pg_class c WHERE c.oid='portal.{table}'::regclass
                """, ct));
            foreach (var (permission, columns) in new[] { ("SELECT", read), ("INSERT", write) })
                Assert.Equal(columns, await Scalar(op, $"""
                    SELECT string_agg(attname,',' ORDER BY attnum) FROM pg_attribute
                    WHERE attrelid='portal.{table}'::regclass AND attnum>0 AND NOT attisdropped
                      AND has_column_privilege('craftos_host_runtime',attrelid,attnum,'{permission}')
                    """, ct));
        }
    }
}
