using System.Security.Cryptography;
using System.Text;
using CraftOS.TimeTracking;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

// Call after PeriodDeliveryChecks.VerifyAsync on the SAME disposable database:
// its actual synthetic pin fixtures already exist. These schema probes do not
// pretend that an administrator's rows are valid authorized transfers. There
// is no application insert/read policy yet, and no new receiver invocation.
internal static class PeriodTransferVoteJournalChecks
{
    private const string PreviousMigration = "20261223150156_PeriodTransferMetadataPins";
    private const string Ready = "SELECT time_tracking.period_transfer_vote_journal_grants_ok()";
    private const string Structure = "SELECT time_tracking.period_transfer_vote_journal_structure_ok()";
    private const string PinReady = "SELECT time_tracking.period_transfer_metadata_grants_ok()";

    private static Guid Id() => Guid.NewGuid();
    private static string Digest(char value) => new(value, 64);
    private static string SqlGuid(Guid? value) => value is Guid id ? $"'{id:D}'::uuid" : "NULL";
    private static string WitnessDigest(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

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

    private static async Task Refused(NpgsqlConnection connection, string state, string sql, CancellationToken ct) =>
        Assert.Equal(state, (await Assert.ThrowsAsync<PostgresException>(() => Execute(connection, sql, ct))).SqlState);

    // Used by a future private populated pg_dump/restore harness only. Hashes
    // are exact full table contents and never log protected witness strings or
    // expose a product read port. No actual dump/restore is run by this method.
    internal static async Task<string[]> SnapshotAsync(string connectionString, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        Assert.True(await Scalar<bool>(connection, Ready, ct));
        await VerifyRuntimeReadinessAsync(connection, ct);
        var snapshots = new List<string>();
        foreach (var table in new[] { "period_transfer_id", "period_transfer_request", "period_transfer_vote", "period_transfer_recheck_intent" })
            snapshots.Add(await Scalar<string>(connection, $"""
                SELECT count(*)::text || '|' || coalesce(encode(sha256(convert_to(
                    string_agg(to_jsonb(r)::text, '' ORDER BY to_jsonb(r)::text),'UTF8')),'hex'),'')
                FROM time_tracking.{table} r
                """, ct));
        return snapshots.ToArray();
    }

    internal static async Task VerifyRuntimeReadinessAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await Execute(connection, "SET ROLE craftos_host_runtime", ct);
        try
        {
            Assert.True(await Scalar<bool>(connection, Structure, ct));
            Assert.True(await Scalar<bool>(connection, Ready, ct));
            await Refused(connection, "42501", "SELECT vote_id FROM time_tracking.period_transfer_vote", ct);
        }
        finally { await Execute(connection, "RESET ROLE", ct); }
    }

    internal sealed record BridgeFixture(Guid Tenant, Guid Company, Guid Request, string Recipient, Guid VoteA, Guid VoteB,
        Guid Intent, Guid AccountA, Guid MemberA, Guid EmployeeA, Guid BranchA,
        Guid AccountB, Guid MemberB, Guid EmployeeB, Guid BranchB);

    // Combined bridge tests supply actual disposable Identity account IDs.
    // Default callers still use isolated random constraint-shape fixtures.
    // This must run BEFORE the cross-module bridge migrations are applied.
    internal static async Task<BridgeFixture> VerifyAfterPeriodDeliveryAsync(string connectionString, CancellationToken ct,
        Guid? priorAccount = null, Guid? actorAccount = null)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        Assert.True(await Scalar<bool>(connection, Ready, ct));
        Assert.True(await Scalar<bool>(connection, PinReady, ct));

        var options = new DbContextOptionsBuilder<TimeTrackingDbContext>();
        TimeTrackingDbContext.Configure(options, connection);
        await using var db = new TimeTrackingDbContext(options.Options);
        // Reversible empty schema, no deletion of the earlier pin journals.
        var pins = await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_approval_pin", ct);
        await Execute(connection, "SET ROLE craftos_time_tracking_owner", ct);
        await db.Database.MigrateAsync(PreviousMigration, ct);
        await Execute(connection, "RESET ROLE", ct);
        Assert.True(await Scalar<bool>(connection, """
            SELECT to_regclass('time_tracking.period_transfer_id') IS NULL
                AND to_regclass('time_tracking.period_transfer_request') IS NULL
                AND to_regclass('time_tracking.period_transfer_vote') IS NULL
                AND to_regclass('time_tracking.period_transfer_recheck_intent') IS NULL
            """, ct));
        Assert.True(await Scalar<bool>(connection, PinReady, ct));
        Assert.Equal(pins, await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_approval_pin", ct));
        await Execute(connection, "SET ROLE craftos_time_tracking_owner", ct);
        await db.Database.MigrateAsync("20261223191000_PeriodTransferVoteJournal", ct);
        await Execute(connection, "RESET ROLE", ct);
        Assert.True(await Scalar<bool>(connection, Ready, ct));
        Assert.False(db.Database.HasPendingModelChanges());

        Guid tenant, company;
        Guid[] periods;
        string recipient;
        // Real fixture rows from the earlier actual period-delivery test.
        // Two existing pins prove referential shape, not chain admissibility.
        await using (var command = new NpgsqlCommand("""
            SELECT tenant_id,company_id,recipient::text,array_agg(period_id ORDER BY period_id)
            FROM time_tracking.period_transfer_approval_pin
            GROUP BY tenant_id,company_id,recipient HAVING count(*)>=2
            ORDER BY tenant_id,company_id,recipient LIMIT 1
            """, connection))
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            Assert.True(await reader.ReadAsync(ct));
            tenant = reader.GetGuid(0); company = reader.GetGuid(1);
            recipient = reader.GetString(2); periods = reader.GetFieldValue<Guid[]>(3);
        }
        Assert.Contains(recipient, new[] { "Payroll", "Projects" });
        var original = periods[0]; var successor = periods[1];
        var request = Id(); var basis = Digest('A');
        var applicantAccount = Id(); var applicantMember = Id(); var applicantEmployee = Id(); var applicantBranch = Id();
        // Those neutral applicant IDs are synthetic shape fixtures only. No
        // actual eligibility is inferred or exposed through this test.
        string Reserve(Guid id, Guid forRequest, string kind, string target) => $"""
            INSERT INTO time_tracking.period_transfer_id(tenant_id,company_id,id,request_id,recipient,kind)
            VALUES ('{tenant:D}','{company:D}','{id:D}','{forRequest:D}','{target}','{kind}')
            """;
        string Request(Guid id, Guid first, Guid next, Guid? previous = null, Guid? priorReceipt = null) => $"""
            INSERT INTO time_tracking.period_transfer_request(tenant_id,company_id,request_id,recipient,
                original_period_id,successor_period_id,predecessor_period_id,predecessor_receipt_id,
                applicant_account_id,applicant_membership_id,applicant_employee_id,applicant_branch_id,
                applicant_workplace_revision,applicant_workplace_key,requested_at_utc_ticks,basis_key)
            VALUES ('{tenant:D}','{company:D}','{id:D}','{recipient}','{first:D}','{next:D}',
                {SqlGuid(previous)},{SqlGuid(priorReceipt)},'{applicantAccount:D}','{applicantMember:D}',
                '{applicantEmployee:D}','{applicantBranch:D}',2,'{Digest('B')}',639020000000000000,'{basis}')
            """;
        var accountA = priorAccount ?? Id(); var memberA = Id(); var employeeA = Id(); var branchA = Id();
        var accountB = actorAccount ?? Id(); var memberB = Id(); var employeeB = Id(); var branchB = Id();
        string Vote(Guid id, string side, Guid account, Guid member, Guid employee, Guid branch,
            string witness = "Synthetic-opaque_Witness", string? witnessKey = null,
            string? requestBasis = null, string? target = null) => $"""
            INSERT INTO time_tracking.period_transfer_vote(tenant_id,company_id,request_id,recipient,
                vote_id,side,decision_kind,decided_at_utc_ticks,signer_account_id,signer_membership_id,
                signer_employee_id,signer_branch_id,workplace_revision,workplace_key,permission_revision,
                basis_key,purpose_key,protected_witness,protected_witness_key)
            VALUES ('{tenant:D}','{company:D}','{request:D}','{target ?? recipient}','{id:D}','{side}','Approve',
                639020000000000007,'{account:D}','{member:D}','{employee:D}','{branch:D}',7,'{Digest('C')}',9,
                '{requestBasis ?? basis}','{Digest('D')}','{witness}','{witnessKey ?? WitnessDigest(witness)}')
            """;

        // The application and even the forced-RLS nonlogin owner cannot use
        // this inert source candidate. Only the private test administrator
        // inserts constraint fixtures below.
        await Execute(connection, "SET ROLE craftos_host_runtime", ct);
        await Refused(connection, "42501", "SELECT vote_id FROM time_tracking.period_transfer_vote", ct);
        await Refused(connection, "42501", "SELECT intent_id FROM time_tracking.period_transfer_recheck_intent", ct);
        await Refused(connection, "42501", Reserve(request, request, "Request", recipient), ct);
        Assert.True(await Scalar<bool>(connection, Structure, ct));
        Assert.True(await Scalar<bool>(connection, Ready, ct));
        await Execute(connection, "RESET ROLE; SET ROLE craftos_time_tracking_owner", ct);
        await Refused(connection, "42501", Reserve(request, request, "Request", recipient), ct);
        Assert.Equal(0L, await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_vote", ct));
        Assert.Equal(0L, await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_recheck_intent", ct));
        await Execute(connection, "RESET ROLE", ct);

        await Execute(connection, Reserve(request, request, "Request", recipient), ct);
        await Execute(connection, Request(request, original, successor), ct);
        await Refused(connection, "23505", Reserve(request, request, "Request", recipient), ct);
        await Refused(connection, "23514", Reserve(Id(), request, "Request", recipient), ct);

        var badRequest = Id();
        await Execute(connection, Reserve(badRequest, badRequest, "Request", recipient), ct);
        await Refused(connection, "23503", Request(badRequest, Id(), successor), ct);
        await Refused(connection, "23514", Request(badRequest, original, successor, Id()), ct);
        await Refused(connection, "23503", Request(badRequest, original, successor, Id(), Id()), ct);
        Assert.Equal(1L, await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_request", ct));

        var voteA = Id();
        await Execute(connection, Reserve(voteA, request, "Vote", recipient), ct);
        await Execute(connection, Vote(voteA, "Original", accountA, memberA, employeeA, branchA), ct);

        // A noncounting immutable intent references one exact prior vote
        // and a different participant. This is only referential shape, no
        // actual pending status, right, actor proof or Identity receipt.
        var intent = Id();
        string Recheck(Guid id, Guid priorId, string side = "New", Guid? actorAccount = null,
            Guid? actorMember = null, Guid? actorEmployee = null, Guid? actorBranch = null,
            string? oldPurpose = null, string? oldWitnessKey = null, string? target = null,
            string actorWitness = "Synthetic-current_RecheckWitness", string? actorWitnessKey = null,
            string priorSide = "Original") => $"""
            INSERT INTO time_tracking.period_transfer_recheck_intent(tenant_id,company_id,request_id,recipient,
                intent_id,prior_vote_id,prior_side,prior_account_id,prior_membership_id,prior_employee_id,
                prior_branch_id,prior_purpose_key,prior_witness_key,basis_key,actor_side,actor_account_id,
                actor_membership_id,actor_employee_id,actor_branch_id,actor_workplace_revision,
                actor_workplace_key,actor_permission_revision,requested_at_utc_ticks,purpose_key,
                actor_protected_witness,actor_protected_witness_key)
            VALUES ('{tenant:D}','{company:D}','{request:D}','{target ?? recipient}','{id:D}','{priorId:D}','{priorSide}',
                '{accountA:D}','{memberA:D}','{employeeA:D}','{branchA:D}','{oldPurpose ?? Digest('D')}',
                '{oldWitnessKey ?? WitnessDigest("Synthetic-opaque_Witness")}','{basis}','{side}',
                '{(actorAccount ?? accountB):D}','{(actorMember ?? memberB):D}','{(actorEmployee ?? employeeB):D}',
                '{(actorBranch ?? branchB):D}',8,'{Digest('E')}',10,639020000000000008,'{Digest('F')}',
                '{actorWitness}','{actorWitnessKey ?? WitnessDigest(actorWitness)}')
            """;
        await Execute(connection, Reserve(intent, request, "Recheck", recipient), ct);
        await Refused(connection, "23503", Recheck(intent, Id()), ct);
        await Refused(connection, "23503", Recheck(intent, voteA, side:"Original", priorSide:"New"), ct);
        await Refused(connection, "23503", Recheck(intent, voteA, oldPurpose:Digest('F')), ct);
        await Refused(connection, "23503", Recheck(intent, voteA, oldWitnessKey:Digest('F')), ct);
        await Refused(connection, "23503", Recheck(intent, voteA,
            target:recipient == "Payroll" ? "Projects" : "Payroll"), ct);
        await Refused(connection, "23514", Recheck(intent, voteA, side:"Original"), ct);
        await Refused(connection, "23514", Recheck(intent, voteA, actorAccount:accountA), ct);
        await Refused(connection, "23514", Recheck(intent, voteA, actorMember:memberA), ct);
        await Refused(connection, "23514", Recheck(intent, voteA, actorEmployee:employeeA), ct);
        await Refused(connection, "23514", Recheck(intent, voteA, actorBranch:branchA), ct);
        await Refused(connection, "23514", Recheck(intent, voteA, actorWitness:"Synthetic-opaque_Witness"), ct);
        await Refused(connection, "23514", Recheck(intent, voteA, actorWitnessKey:Digest('A')), ct);
        await Execute(connection, Recheck(intent, voteA), ct);
        await Refused(connection, "23505", Recheck(intent, voteA), ct);
        Assert.Equal(1L, await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_recheck_intent", ct));
        Assert.Equal(1L, await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_vote", ct));

        var tryVote = Id();
        await Execute(connection, Reserve(tryVote, request, "Vote", recipient), ct);
        await Refused(connection, "23505", Vote(tryVote, "Original", accountB, memberB, employeeB, branchB), ct);
        await Refused(connection, "23505", Vote(tryVote, "New", accountA, memberB, employeeB, branchB), ct);
        await Refused(connection, "23505", Vote(tryVote, "New", accountB, memberA, employeeB, branchB), ct);
        await Refused(connection, "23505", Vote(tryVote, "New", accountB, memberB, employeeA, branchB), ct);
        await Refused(connection, "23503", Vote(tryVote, "New", accountB, memberB, employeeB, branchB,
            requestBasis: Digest('F')), ct);
        await Refused(connection, "23503", Vote(tryVote, "New", accountB, memberB, employeeB, branchB,
            target: recipient == "Payroll" ? "Projects" : "Payroll"), ct);
        await Refused(connection, "23514", Vote(tryVote, "New", accountB, memberB, employeeB, branchB,
            witnessKey: Digest('F')), ct);
        await Refused(connection, "23514", Vote(tryVote, "New", accountB, memberB, employeeB, branchB,
            witness: "bad witness"), ct);
        await Refused(connection, "23514", Vote(tryVote, "New", accountB, memberB, employeeB, branchB,
            witness: "NichtASCIIä"), ct);
        await Refused(connection, "23514", Vote(tryVote, "New", accountB, memberB, employeeB, branchB,
            witness: new string('A',16_385)), ct);
        await Refused(connection, "23514", Vote(tryVote, "Unknown", accountB, memberB, employeeB, branchB), ct);
        Assert.Equal(1L, await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_vote", ct));

        await Execute(connection, Vote(tryVote, "New", accountB, memberB, employeeB, branchB,
            witness: "Synthetic-opaque_Witness2"), ct);
        Assert.Equal(2L, await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_vote", ct));
        // A non-null exact foreign-key candidate exists, but no Identity
        // cross-schema binding or runtime REFERENCES privilege exists yet.
        Assert.False(await Scalar<bool>(connection, """
            SELECT has_any_column_privilege('craftos_host_runtime','time_tracking.period_transfer_vote','REFERENCES')
                    OR has_any_column_privilege('craftos_host_runtime','time_tracking.period_transfer_recheck_intent','REFERENCES')
            """, ct));

        await Execute(connection, "GRANT SELECT (vote_id) ON time_tracking.period_transfer_vote TO craftos_host_runtime", ct);
        try { Assert.False(await Scalar<bool>(connection, Ready, ct)); }
        finally { await Execute(connection, "REVOKE SELECT (vote_id) ON time_tracking.period_transfer_vote FROM craftos_host_runtime", ct); }
        await Execute(connection, "GRANT SELECT (intent_id) ON time_tracking.period_transfer_recheck_intent TO craftos_host_runtime", ct);
        try { Assert.False(await Scalar<bool>(connection, Ready, ct)); }
        finally { await Execute(connection, "REVOKE SELECT (intent_id) ON time_tracking.period_transfer_recheck_intent FROM craftos_host_runtime", ct); }
        await Execute(connection, """
            CREATE POLICY inert_probe ON time_tracking.period_transfer_vote FOR SELECT TO craftos_host_runtime USING (false)
            """, ct);
        try { Assert.False(await Scalar<bool>(connection, Ready, ct)); }
        finally { await Execute(connection, "DROP POLICY inert_probe ON time_tracking.period_transfer_vote", ct); }
        Assert.True(await Scalar<bool>(connection, Ready, ct));
        // The only runtime additions are the two exact, owner-issued boolean EXECUTE entries.
        foreach (var name in new[] { "period_transfer_vote_journal_structure_ok", "period_transfer_vote_journal_grants_ok" })
        {
            var function = $"time_tracking.{name}()";
            foreach (var alter in new[] {
                $"REVOKE EXECUTE ON FUNCTION {function} FROM craftos_host_runtime",
                $"GRANT EXECUTE ON FUNCTION {function} TO craftos_host_runtime WITH GRANT OPTION",
                $"GRANT EXECUTE ON FUNCTION {function} TO PUBLIC",
                $"GRANT EXECUTE ON FUNCTION {function} TO craftos_payroll_owner" })
            {
                await Execute(connection, "BEGIN", ct);
                try
                {
                    await Execute(connection, "SET LOCAL ROLE craftos_time_tracking_owner; " + alter, ct);
                    Assert.False(await Scalar<bool>(connection, Ready, ct));
                }
                finally { await Execute(connection, "ROLLBACK", ct); }
                await VerifyRuntimeReadinessAsync(connection, ct);
            }
            Assert.False(await Scalar<bool>(connection, $"SELECT has_function_privilege('craftos_payroll_owner','{function}','EXECUTE')", ct));
        }
        foreach (var alter in new[] {
            "REVOKE USAGE ON SCHEMA time_tracking FROM craftos_host_runtime",
            "ALTER TABLE time_tracking.period_transfer_vote ADD CONSTRAINT inert_probe CHECK (true)",
            "CREATE POLICY inert_probe ON time_tracking.period_transfer_vote FOR SELECT TO craftos_host_runtime USING (false)",
            "CREATE FUNCTION time_tracking.inert_probe_trigger() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RETURN NEW; END;'; CREATE TRIGGER inert_probe BEFORE INSERT ON time_tracking.period_transfer_vote FOR EACH ROW EXECUTE FUNCTION time_tracking.inert_probe_trigger()" })
        {
            await Execute(connection, "BEGIN", ct);
            try
            {
                await Execute(connection, "SET LOCAL ROLE craftos_time_tracking_owner; " + alter, ct);
                Assert.False(await Scalar<bool>(connection, Ready, ct));
            }
            finally { await Execute(connection, "ROLLBACK", ct); }
            await VerifyRuntimeReadinessAsync(connection, ct);
        }
        Assert.True(await Scalar<bool>(connection, PinReady, ct));

        await Execute(connection, "SET ROLE craftos_time_tracking_owner", ct);
        Assert.Equal(0L, await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_vote", ct));
        Assert.Equal(0L, await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_recheck_intent", ct));
        await Execute(connection, "RESET ROLE", ct);
        var snapshot = await SnapshotAsync(connectionString, ct);
        await Execute(connection, "SET ROLE craftos_time_tracking_owner", ct);
        Assert.Equal("0A000", (await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.MigrateAsync(PreviousMigration, ct))).SqlState);
        await Execute(connection, "RESET ROLE", ct);
        Assert.Equal(snapshot, await SnapshotAsync(connectionString, ct));
        Assert.True(await Scalar<bool>(connection, Ready, ct));
        Assert.Equal(pins, await Scalar<long>(connection, "SELECT count(*) FROM time_tracking.period_transfer_approval_pin", ct));
        return new(tenant, company, request, recipient, voteA, tryVote, intent, accountA, memberA, employeeA, branchA,
            accountB, memberB, employeeB, branchB);
    }
}
