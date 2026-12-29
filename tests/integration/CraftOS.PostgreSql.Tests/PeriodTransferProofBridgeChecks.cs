using System.Security.Cryptography;
using System.Text;
using CraftOS.Identity;
using CraftOS.TimeTracking;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

// Private structural fixture only. Caller must first prepare actual synthetic
// period delivery pins, inert TT journal, and two distinct Identity-owned
// personal generations in this SAME disposable database. Do not execute
// either module's bridge migration before this method. No new runtime path.
internal static class PeriodTransferProofBridgeChecks
{
    internal sealed record Generation(Guid Account, Guid Session, Guid Id);
    private const string Journal = "20261223191000_PeriodTransferVoteJournal";
    private const string References = "20261223210500_PeriodTransferProofReferences";
    private const string Generations = "20261223161000_PersonalSessionGenerations";
    private const string Proof = "20261223211000_PeriodTransferVoteProof";
    private const string TTReady = "SELECT time_tracking.period_transfer_vote_journal_grants_ok()";
    private const string IdReady = "SELECT identity.period_transfer_vote_proof_grants_ok()";
    private const string Structure = "SELECT time_tracking.period_transfer_vote_journal_structure_ok()";
    private const string ExtraFk = """
        CREATE TABLE identity.test_extra_transfer_fk (
            tenant_id uuid,company_id uuid,request_id uuid,recipient character varying(8),prior_side text,vote_id uuid,
            prior_account_id uuid,prior_membership_id uuid,prior_employee_id uuid,prior_branch_id uuid,
            prior_purpose_key text,prior_witness_key text,
            CONSTRAINT unexpected_vote_fk FOREIGN KEY(tenant_id,company_id,request_id,recipient,prior_side,vote_id,
                prior_account_id,prior_membership_id,prior_employee_id,prior_branch_id,prior_purpose_key,prior_witness_key)
                REFERENCES time_tracking.period_transfer_vote(tenant_id,company_id,request_id,recipient,side,vote_id,
                    signer_account_id,signer_membership_id,signer_employee_id,signer_branch_id,purpose_key,protected_witness_key)
        );
        """;
    private static string D(char c) => new(c,64);
    private static string H(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    private static async Task Exec(NpgsqlConnection c, string sql, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(sql,c);
        await q.ExecuteNonQueryAsync(ct);
    }
    private static async Task<T> Scalar<T>(NpgsqlConnection c, string sql, CancellationToken ct)
    {
        await using var q = new NpgsqlCommand(sql,c);
        return Assert.IsType<T>(await q.ExecuteScalarAsync(ct));
    }
    private static async Task Denied(NpgsqlConnection c,string state,string sql,CancellationToken ct) =>
        Assert.Equal(state,(await Assert.ThrowsAsync<PostgresException>(()=>Exec(c,sql,ct))).SqlState);

    // Call before and after an actual private full pg_dump/restore. Contains
    // no proof plaintext or credentials; only exact count/hash. This method
    // itself does not perform or claim a backup/restore.
    internal static async Task<string> SnapshotAsync(string connectionString,CancellationToken ct)
    {
        await using var c = new NpgsqlConnection(connectionString);
        await c.OpenAsync(ct);
        Assert.True(await Scalar<bool>(c,TTReady,ct));
        Assert.True(await Scalar<bool>(c,IdReady,ct));
        await VerifyRuntimeReadinessAsync(c,ct);
        return await Scalar<string>(c,"""
            SELECT count(*)::text || '|' || coalesce(encode(sha256(convert_to(
                string_agg(to_jsonb(r)::text,'' ORDER BY to_jsonb(r)::text),'UTF8')),'hex'),'')
            FROM identity.period_transfer_vote_proof r
            """,ct);
    }

    private static async Task VerifyRuntimeReadinessAsync(NpgsqlConnection c,CancellationToken ct)
    {
        await Exec(c,"SET ROLE craftos_host_runtime",ct);
        try
        {
            Assert.True(await Scalar<bool>(c,Structure,ct));
            Assert.True(await Scalar<bool>(c,TTReady,ct));
            Assert.True(await Scalar<bool>(c,IdReady,ct));
            await Denied(c,"42501","SELECT vote_id FROM identity.period_transfer_vote_proof",ct);
            await Denied(c,"42501","SELECT vote_id FROM time_tracking.period_transfer_vote",ct);
        }
        finally { await Exec(c,"RESET ROLE",ct); }
    }

    internal static async Task VerifyAfterPrerequisitesAsync(string connectionString,Generation prior,Generation actor,CancellationToken ct)
    {
        Assert.NotEqual(prior.Account,actor.Account);
        Assert.NotEqual(prior.Session,actor.Session);
        await using var c = new NpgsqlConnection(connectionString);
        await c.OpenAsync(ct);
        foreach (var g in new[]{prior,actor})
            Assert.Equal(1L,await Scalar<long>(c,$"""
                SELECT count(*) FROM identity.personal_session_generation
                WHERE account_id='{g.Account:D}' AND session_id='{g.Session:D}' AND generation_id='{g.Id:D}'
                """,ct));
        var fixture = await PeriodTransferVoteJournalChecks.VerifyAfterPeriodDeliveryAsync(connectionString,ct,
            prior.Account,actor.Account);
        Assert.True(await Scalar<bool>(c,Structure,ct));
        Assert.True(await Scalar<bool>(c,TTReady,ct));
        var ttOptions = new DbContextOptionsBuilder<TimeTrackingDbContext>();
        TimeTrackingDbContext.Configure(ttOptions,c);
        await using var time = new TimeTrackingDbContext(ttOptions.Options);
        var idOptions = new DbContextOptionsBuilder<IdentityDbContext>();
        IdentityDbContext.Configure(idOptions,c);
        await using var identity = new IdentityDbContext(idOptions.Options);
        var structure = await Scalar<string>(c,
            "SELECT pg_get_functiondef('time_tracking.period_transfer_vote_journal_structure_ok()'::regprocedure)",ct);

        // A private administrator could make an unexpected cross-owner FK
        // before any grant. The TT preflight must deny, even though its
        // prior inert structure function only pins its own constraints.
        await Exec(c,ExtraFk,ct);
        try
        {
            await Exec(c,"SET ROLE craftos_time_tracking_owner",ct);
            Assert.Equal("P0001",(await Assert.ThrowsAsync<PostgresException>(()=>time.Database.MigrateAsync(References,ct))).SqlState);
        }
        finally { await Exec(c,"RESET ROLE; DROP TABLE identity.test_extra_transfer_fk",ct); }
        Assert.True(await Scalar<bool>(c,TTReady,ct));

        // Independent, real role-scoped migrations, not one shared transaction.
        await Exec(c,"SET ROLE craftos_time_tracking_owner",ct);
        await time.Database.MigrateAsync(References,ct);
        await Exec(c,"RESET ROLE; SET ROLE craftos_identity_owner",ct);
        await Exec(c,ExtraFk,ct);
        try
        {
            Assert.Equal("P0001",(await Assert.ThrowsAsync<PostgresException>(()=>identity.Database.MigrateAsync(Proof,ct))).SqlState);
        }
        finally { await Exec(c,"DROP TABLE identity.test_extra_transfer_fk",ct); }
        await identity.Database.MigrateAsync(Proof,ct);
        await Exec(c,"RESET ROLE",ct);
        Assert.True(await Scalar<bool>(c,TTReady,ct));
        Assert.True(await Scalar<bool>(c,IdReady,ct));
        Assert.Equal(structure,await Scalar<string>(c,
            "SELECT pg_get_functiondef('time_tracking.period_transfer_vote_journal_structure_ok()'::regprocedure)",ct));
        Assert.False(time.Database.HasPendingModelChanges());
        Assert.False(identity.Database.HasPendingModelChanges());

        // Revoke cannot run while the exact cross-schema FKs still exist.
        await Exec(c,"SET ROLE craftos_time_tracking_owner",ct);
        Assert.Equal("0A000",(await Assert.ThrowsAsync<PostgresException>(()=>time.Database.MigrateAsync(Journal,ct))).SqlState);
        await Exec(c,"RESET ROLE; SET ROLE craftos_identity_owner",ct);
        await identity.Database.MigrateAsync(Generations,ct);
        await Exec(c,"RESET ROLE; SET ROLE craftos_time_tracking_owner",ct);
        await time.Database.MigrateAsync(Journal,ct);
        await Exec(c,"RESET ROLE",ct);
        Assert.True(await Scalar<bool>(c,TTReady,ct));
        Assert.False(await Scalar<bool>(c,"SELECT has_schema_privilege('craftos_identity_owner','time_tracking','USAGE')",ct));
        Assert.True(await Scalar<bool>(c,"SELECT to_regclass('identity.period_transfer_vote_proof') IS NULL",ct));
        await Exec(c,"SET ROLE craftos_time_tracking_owner",ct);
        await time.Database.MigrateAsync(References,ct);
        await Exec(c,"RESET ROLE; SET ROLE craftos_identity_owner",ct);
        await identity.Database.MigrateAsync(Proof,ct);
        await Exec(c,"RESET ROLE",ct);

        // Exact ACL coverage and no foreign raw SELECT/EXECUTE. Even the
        // nonlogin owner sees zero own proof rows under FORCE RLS.
        Assert.Equal(28L,await Scalar<long>(c,"""
            SELECT count(*) FROM pg_class r JOIN pg_attribute a ON a.attrelid=r.oid
            CROSS JOIN LATERAL aclexplode(CASE WHEN cardinality(a.attacl)>0 THEN a.attacl ELSE NULL::aclitem[] END) x
            WHERE r.relnamespace='time_tracking'::regnamespace
                AND x.grantee=to_regrole('craftos_identity_owner') AND x.privilege_type='REFERENCES'
                AND NOT x.is_grantable
            """,ct));
        await Exec(c,"SET ROLE craftos_identity_owner",ct);
        await Denied(c,"42501","SELECT vote_id FROM time_tracking.period_transfer_vote",ct);
        await Denied(c,"42501","SELECT intent_id FROM time_tracking.period_transfer_recheck_intent",ct);
        await Denied(c,"42501","SELECT time_tracking.period_transfer_vote_journal_grants_ok()",ct);
        Assert.Equal(0L,await Scalar<long>(c,"SELECT count(*) FROM identity.period_transfer_vote_proof",ct));
        await Exec(c,"RESET ROLE; SET ROLE craftos_host_runtime",ct);
        await Denied(c,"42501","SELECT vote_id FROM identity.period_transfer_vote_proof",ct);
        Assert.True(await Scalar<bool>(c,IdReady,ct));
        Assert.True(await Scalar<bool>(c,Structure,ct));
        Assert.True(await Scalar<bool>(c,TTReady,ct));
        await Exec(c,"RESET ROLE",ct);
        Assert.False(await Scalar<bool>(c,"""
            SELECT has_any_column_privilege('craftos_host_runtime','time_tracking.period_transfer_vote','REFERENCES')
                OR has_any_column_privilege('craftos_host_runtime','time_tracking.period_transfer_recheck_intent','REFERENCES')
            """,ct));

        string Insert(bool recheck,Guid voteId,Guid? intentId=null,string? oldPurpose=null,Guid? actorId=null,
            Guid? priorGeneration=null,Guid? actorGeneration=null,bool partial=false,long actorTicks=639020000000000008)
        {
            var a = recheck ? prior : actor;
            var priorMember = recheck ? fixture.MemberA : fixture.MemberB;
            var priorEmployee = recheck ? fixture.EmployeeA : fixture.EmployeeB;
            var priorBranch = recheck ? fixture.BranchA : fixture.BranchB;
            var priorSide = recheck ? "Original" : "New";
            var witness = H(recheck ? "Synthetic-opaque_Witness" : "Synthetic-opaque_Witness2");
            string SqlActor() => recheck
                ? $"'{(intentId??fixture.Intent):D}','New','{(actorId??actor.Account):D}','{fixture.MemberB:D}','{fixture.EmployeeB:D}'," +
                  $"'{fixture.BranchB:D}','{D('F')}','{H("Synthetic-current_RecheckWitness")}','{actor.Session:D}'," +
                  (partial ? "NULL," : $"'{(actorGeneration??actor.Id):D}',") + actorTicks.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : "NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL,NULL";
            return $"""
                INSERT INTO identity.period_transfer_vote_proof(tenant_id,company_id,request_id,recipient,
                    prior_side,vote_id,prior_account_id,prior_membership_id,prior_employee_id,prior_branch_id,
                    prior_purpose_key,prior_witness_key,prior_session_id,prior_generation_id,prior_captured_utc_ticks,
                    verified_utc_ticks,source_kind,intent_id,actor_side,actor_account_id,actor_membership_id,
                    actor_employee_id,actor_branch_id,actor_purpose_key,actor_witness_key,actor_session_id,
                    actor_generation_id,actor_captured_utc_ticks)
                VALUES ('{fixture.Tenant:D}','{fixture.Company:D}','{fixture.Request:D}','{fixture.Recipient}',
                    '{priorSide}','{voteId:D}','{a.Account:D}','{priorMember:D}','{priorEmployee:D}','{priorBranch:D}',
                    '{oldPurpose??D('D')}','{witness}','{a.Session:D}','{(priorGeneration??a.Id):D}',639020000000000007,
                    639020000000000009,'{(recheck?"Recheck":"Direct")}',{SqlActor()})
                """;
        }

        // Synthetic shape insertions only, by the private test administrator.
        // They are not authentic sealed proofs or authority; live application
        // and even the Identity owner write remain denied.
        var exact = Insert(true,fixture.VoteA);
        await Exec(c,"SET ROLE craftos_identity_owner",ct);
        await Denied(c,"42501",exact,ct);
        await Exec(c,"RESET ROLE",ct);
        await Denied(c,"23503",Insert(true,Guid.NewGuid()),ct);
        await Denied(c,"23503",Insert(true,fixture.VoteA,intentId:Guid.NewGuid()),ct);
        await Denied(c,"23503",Insert(true,fixture.VoteA,oldPurpose:D('A')),ct);
        await Denied(c,"23503",Insert(true,fixture.VoteA,actorId:Guid.NewGuid()),ct);
        await Denied(c,"23503",Insert(true,fixture.VoteA,priorGeneration:Guid.NewGuid()),ct);
        await Denied(c,"23503",Insert(true,fixture.VoteA,actorGeneration:Guid.NewGuid()),ct);
        await Denied(c,"23514",Insert(true,fixture.VoteA,partial:true),ct);
        await Denied(c,"23514",Insert(true,fixture.VoteA,actorTicks:639020000000000006),ct);
        await Exec(c,exact,ct);
        await Denied(c,"23505",exact,ct);
        // Same prior vote cannot acquire an alternative Direct binding.
        await Denied(c,"23505",$"""
            INSERT INTO identity.period_transfer_vote_proof(tenant_id,company_id,request_id,recipient,
                prior_side,vote_id,prior_account_id,prior_membership_id,prior_employee_id,prior_branch_id,
                prior_purpose_key,prior_witness_key,prior_session_id,prior_generation_id,prior_captured_utc_ticks,
                verified_utc_ticks,source_kind)
            SELECT tenant_id,company_id,request_id,recipient,prior_side,vote_id,prior_account_id,prior_membership_id,
                prior_employee_id,prior_branch_id,prior_purpose_key,prior_witness_key,prior_session_id,prior_generation_id,
                prior_captured_utc_ticks,verified_utc_ticks,'Direct'
            FROM identity.period_transfer_vote_proof WHERE vote_id='{fixture.VoteA:D}'
            """,ct);
        var direct = Insert(false,fixture.VoteB);
        await Exec(c,direct,ct);
        await Denied(c,"23505",direct,ct);
        Assert.Equal(2L,await Scalar<long>(c,"SELECT count(*) FROM identity.period_transfer_vote_proof",ct));
        // No second binding or source replacement can occur through runtime
        // or the nonlogin schema owner after immutable receipt creation.
        await Exec(c,"SET ROLE craftos_identity_owner",ct);
        Assert.Equal(0L,await Scalar<long>(c,"SELECT count(*) FROM identity.period_transfer_vote_proof",ct));
        Assert.Equal(0L,await Scalar<long>(c,"WITH u AS (UPDATE identity.period_transfer_vote_proof SET source_kind='Direct' RETURNING 1) SELECT count(*) FROM u",ct));
        await Exec(c,"RESET ROLE",ct);

        foreach (var (alter,undo) in new (string,string)[]
        {
            ("REVOKE REFERENCES (vote_id) ON time_tracking.period_transfer_vote FROM craftos_identity_owner",
             "GRANT REFERENCES (vote_id) ON time_tracking.period_transfer_vote TO craftos_identity_owner"),
            ("GRANT REFERENCES (protected_witness) ON time_tracking.period_transfer_vote TO craftos_identity_owner",
             "REVOKE REFERENCES (protected_witness) ON time_tracking.period_transfer_vote FROM craftos_identity_owner"),
            ("GRANT REFERENCES (intent_id) ON time_tracking.period_transfer_recheck_intent TO craftos_identity_owner WITH GRANT OPTION",
             "REVOKE GRANT OPTION FOR REFERENCES (intent_id) ON time_tracking.period_transfer_recheck_intent FROM craftos_identity_owner"),
            ("GRANT SELECT ON time_tracking.period_transfer_vote TO craftos_identity_owner",
             "REVOKE SELECT ON time_tracking.period_transfer_vote FROM craftos_identity_owner")
        })
        {
            await Exec(c,"SET ROLE craftos_time_tracking_owner; "+alter+"; RESET ROLE",ct);
            try { Assert.False(await Scalar<bool>(c,TTReady,ct)); Assert.True(await Scalar<bool>(c,Structure,ct)); }
            finally { await Exec(c,"SET ROLE craftos_time_tracking_owner; "+undo+"; RESET ROLE",ct); }
            Assert.True(await Scalar<bool>(c,TTReady,ct));
        }
        // An actual sequence does not broaden access by merely existing;
        // granting its usage must still make the exact cross-schema guard unhealthy.
        await Exec(c,"BEGIN; SET LOCAL ROLE craftos_time_tracking_owner; CREATE SEQUENCE time_tracking.qa_transfer_sequence",ct);
        try
        {
            Assert.True(await Scalar<bool>(c,TTReady,ct));
            await Exec(c,"GRANT USAGE ON SEQUENCE time_tracking.qa_transfer_sequence TO craftos_identity_owner",ct);
            Assert.False(await Scalar<bool>(c,TTReady,ct));
            Assert.True(await Scalar<bool>(c,Structure,ct));
        }
        finally { await Exec(c,"ROLLBACK",ct); }
        Assert.True(await Scalar<bool>(c,TTReady,ct));
        await Exec(c,"SET ROLE craftos_identity_owner; GRANT SELECT (vote_id) ON identity.period_transfer_vote_proof TO craftos_host_runtime; RESET ROLE",ct);
        try { Assert.False(await Scalar<bool>(c,IdReady,ct)); }
        finally { await Exec(c,"SET ROLE craftos_identity_owner; REVOKE SELECT (vote_id) ON identity.period_transfer_vote_proof FROM craftos_host_runtime; RESET ROLE",ct); }
        // Only the exact owner-issued, non-grantable runtime boolean EXECUTE is valid.
        foreach (var alter in new[] {
            "REVOKE EXECUTE ON FUNCTION identity.period_transfer_vote_proof_grants_ok() FROM craftos_host_runtime",
            "GRANT EXECUTE ON FUNCTION identity.period_transfer_vote_proof_grants_ok() TO craftos_host_runtime WITH GRANT OPTION",
            "GRANT EXECUTE ON FUNCTION identity.period_transfer_vote_proof_grants_ok() TO PUBLIC",
            "GRANT EXECUTE ON FUNCTION identity.period_transfer_vote_proof_grants_ok() TO craftos_payroll_owner",
            "REVOKE USAGE ON SCHEMA identity FROM craftos_host_runtime",
            "ALTER TABLE identity.period_transfer_vote_proof ADD CONSTRAINT inert_probe CHECK (true)",
            "CREATE POLICY inert_probe ON identity.period_transfer_vote_proof FOR SELECT TO craftos_host_runtime USING (false)",
            "CREATE FUNCTION identity.inert_probe_trigger() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RETURN NEW; END;'; CREATE TRIGGER inert_probe BEFORE INSERT ON identity.period_transfer_vote_proof FOR EACH ROW EXECUTE FUNCTION identity.inert_probe_trigger()" })
        {
            await Exec(c,"BEGIN",ct);
            try
            {
                await Exec(c,"SET LOCAL ROLE craftos_identity_owner; "+alter,ct);
                Assert.False(await Scalar<bool>(c,IdReady,ct));
            }
            finally { await Exec(c,"ROLLBACK",ct); }
            await VerifyRuntimeReadinessAsync(c,ct);
        }
        Assert.False(await Scalar<bool>(c,"SELECT has_function_privilege('craftos_payroll_owner','identity.period_transfer_vote_proof_grants_ok()','EXECUTE')",ct));
        // Exact final inventory must reject even a second FK created by
        // the approved owner using only its approved column privileges.
        await Exec(c,"BEGIN; SET LOCAL ROLE craftos_identity_owner;",ct);
        try
        {
            await Exec(c,ExtraFk,ct);
            Assert.False(await Scalar<bool>(c,IdReady,ct));
        }
        finally { await Exec(c,"ROLLBACK",ct); }
        Assert.True(await Scalar<bool>(c,IdReady,ct));
        // Role-membership drift must not make any runtime/other actor able
        // to assume the nonlogin Identity schema owner.
        await Exec(c,"BEGIN; GRANT craftos_identity_owner TO craftos_host_runtime WITH INHERIT FALSE, SET TRUE, ADMIN FALSE;",ct);
        try
        {
            Assert.False(await Scalar<bool>(c,TTReady,ct));
            Assert.False(await Scalar<bool>(c,IdReady,ct));
        }
        finally { await Exec(c,"ROLLBACK",ct); }
        Assert.True(await Scalar<bool>(c,TTReady,ct));
        Assert.True(await Scalar<bool>(c,IdReady,ct));
        var snapshot = await SnapshotAsync(connectionString,ct);
        await Exec(c,"SET ROLE craftos_identity_owner",ct);
        Assert.Equal("0A000",(await Assert.ThrowsAsync<PostgresException>(()=>identity.Database.MigrateAsync(Generations,ct))).SqlState);
        await Exec(c,"RESET ROLE",ct);
        Assert.Equal(snapshot,await SnapshotAsync(connectionString,ct));
    }
}
