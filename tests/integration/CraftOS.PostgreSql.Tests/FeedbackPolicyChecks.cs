using System.Data;
using CraftOS.CustomerPortal;
using Npgsql;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static partial class FeedbackAccessChecks
{
    private static string Lock(int n, bool shared = false)
    {
        var (hi, lo) = FeedbackReleaseLock.Key(Tenant, Scope(n).GrantId);
        return $"SELECT pg_catalog.pg_advisory_xact_lock{(shared ? "_shared" : "")}({hi},{lo});";
    }

    private static string Setting(string name, object value) =>
        $"SELECT set_config('craftos.{name}','{value}',true);";

    private static string Purpose(int n, bool staff = false) =>
        Setting("tenant_id", Tenant) + Setting("portal", staff ? "feedback-staff-v1" : "feedback-redeem-v1") +
        Setting("actor_id", staff ? Actor.ToString() : "") + Setting("companies", staff ? Company.ToString() : "") +
        Setting("feedback_membership_id", staff ? Member.ToString() : "") +
        Setting("feedback_employee_id", staff ? Employee.ToString() : "") +
        Setting("feedback_grant_id", Id(2, n)) + Setting("feedback_company_id", Company) +
        Setting("feedback_customer_id", Customer) + Setting("feedback_order_id", Id(6, n)) +
        Setting("feedback_invitation_id", Id(3, n));

    private static async Task<object?> Read(NpgsqlConnection connection, string setup, string query, CancellationToken ct,
        IsolationLevel isolation = IsolationLevel.ReadCommitted)
    {
        await using var tx = await connection.BeginTransactionAsync(isolation, ct);
        await Exec(connection, setup, ct, tx);
        var value = await Scalar(connection, query, ct, tx);
        await tx.RollbackAsync(ct);
        return value;
    }

    internal static async Task Policies(string connection, CancellationToken ct)
    {
        await using var op = new NpgsqlConnection(connection);
        await using var migration = await Migrate(op, null, ct);
        await using var db = await Runtime(connection, ct);
        var runtime = Session(db);
        // Independently computed SHA256 / signed, big-endian Int32 vectors
        // exercise all four high/low sign combinations in the actual RLS.
        foreach (var (n, high, low) in new[]
        {
            (1, 1632788097, -1646893919), (2, -942502353, 1697478929),
            (3, 1607460896, 1381075474), (5, -745670590, -1165617336)
        })
        {
            Assert.Equal((high, low), FeedbackReleaseLock.Key(Tenant, Scope(n).GrantId));
            await Seed(op, n, ct);
            await Atomic(runtime, Lock(n) + Purpose(n, true) + GateRow(n) + InvitationRow(n), ct);
            Assert.Equal(true, await Read(runtime, Lock(n) + Purpose(n), "SELECT active FROM portal.feedback_release_gate", ct));
            Assert.Equal(Id(3, n), await Read(runtime, Lock(n) + Purpose(n), "SELECT invitation_id FROM portal.feedback_invitation", ct));
        }

        const string gate = "SELECT active FROM portal.feedback_release_gate";
        const string invite = "SELECT invitation_id FROM portal.feedback_invitation";
        var redeem = Lock(1) + Purpose(1);
        var staff = Lock(1) + Purpose(1, true);
        Task Deny(string sql) => Reject("42501", () => Atomic(runtime, sql, ct));
        Assert.Null(await Scalar(runtime, gate, ct));
        Assert.Null(await Scalar(runtime, invite, ct));
        foreach (var invalid in new[]
        {
            Purpose(1), Lock(2) + Purpose(1), Lock(1, shared: true) + Purpose(1),
            // Same high and low words as release 1, but the wrong key family.
            "SELECT pg_advisory_xact_lock(7012771480561149089::bigint);" + Purpose(1), Lock(1),
            redeem + Setting("tenant_id", Id(1, 2)), redeem + Setting("feedback_grant_id", Id(2, 2)),
            redeem + Setting("feedback_customer_id", Id(4, 2)), redeem + Setting("feedback_company_id", Id(5, 2)),
            redeem + Setting("feedback_order_id", Id(6, 2)), redeem + Setting("feedback_invitation_id", ""),
            redeem + Setting("actor_id", Actor), redeem + Setting("feedback_employee_id", Employee),
            redeem + Setting("companies", Company), redeem + Setting("feedback_membership_id", Member),
            staff + Setting("actor_id", ""), staff + Setting("feedback_membership_id", ""),
            staff + Setting("feedback_employee_id", Guid.Empty), staff + Setting("companies", Company + "," + Id(5, 2)),
            staff + Setting("portal", "manage"), staff + Setting("portal", "results"),
            redeem + Setting("portal", "own"), redeem + Setting("portal", "feedback-redeem-v2")
        })
        {
            Assert.Null(await Read(runtime, invalid, gate, ct));
            Assert.Null(await Read(runtime, invalid, invite, ct));
            await Deny(invalid + ClaimRow(1, "stars"));
        }
        Assert.Null(await Read(runtime, redeem + Setting("feedback_invitation_id", Id(3, 2)), invite, ct));
        Assert.Null(await Read(runtime, redeem, gate, ct, IsolationLevel.RepeatableRead));
        Assert.Null(await Read(runtime, staff, gate, ct, IsolationLevel.Serializable));
        foreach (var (n, offset) in new[] { (6, "-interval '8 days'"), (7, "+interval '1 day'") })
        {
            await Seed(op, n, ct);
            var time = $"({At}{offset})";
            await Atomic(op, GateRow(n) + InvitationRow(n).Replace(At, time), ct);
            Assert.Equal(Id(3, n), await Read(runtime, Lock(n) + Purpose(n, true), invite, ct));
            Assert.Null(await Read(runtime, Lock(n) + Purpose(n), invite, ct));
            await Deny(Lock(n) + Purpose(n) + ClaimRow(n, "skip").Replace(At, time));
        }

        foreach (var sql in new[]
        {
            "SELECT * FROM portal.feedback_release_gate", "SELECT grant_id FROM portal.feedback_release_gate",
            "SELECT active FROM portal.feedback_release_gate WHERE tenant_id IS NOT NULL", gate + " FOR SHARE",
            gate + " FOR UPDATE", "SELECT digest FROM portal.feedback_invitation", invite + " FOR SHARE",
            "SELECT issued_by FROM portal.feedback_invitation", "SELECT issuer_membership_id FROM portal.feedback_invitation",
            "SELECT successor_invitation_id FROM portal.feedback_terminal_claim",
            "SELECT revoked_by FROM portal.feedback_revocation", "SELECT invitation_id FROM portal.feedback_receipt",
            "UPDATE portal.case_rating SET score=5", "DELETE FROM portal.case_rating"
        })
            await Deny(redeem + sql);
        foreach (var table in new[] { "feedback_release_gate", "feedback_invitation", "feedback_terminal_claim",
            "feedback_revocation", "feedback_receipt" })
        {
            await Deny(staff + $"UPDATE portal.{table} SET tenant_id='{Tenant}'");
            await Deny(staff + $"DELETE FROM portal.{table}");
            await Deny(staff + $"TRUNCATE portal.{table}");
            await Deny(staff + $"SELECT * FROM portal.{table}");
        }

        await Seed(op, 4, ct);
        var fourth = Lock(4) + Purpose(4, true);
        await Deny(Lock(4) + Purpose(4) + GateRow(4));
        await Deny(fourth + GateRow(4, active: false));
        await Deny(fourth.Replace(Customer.ToString(), Guid.Empty.ToString()) +
            GateRow(4).Replace(Customer.ToString(), Guid.Empty.ToString()));
        await Deny(staff + GateRow(4));
        await Deny(fourth + GateRow(4) + InvitationRow(4).Replace(Actor.ToString(), Recipient.ToString()));
        await Deny(fourth + GateRow(4) + InvitationRow(4).Replace(Member.ToString(), Employee.ToString()));
        await Deny(fourth + GateRow(4) + InvitationRow(4).TrimEnd(';') + " RETURNING digest");
        await Deny(fourth + GateRow(4) + Purpose(4) + InvitationRow(4));
        await Deny(staff + ClaimRow(1, "skip"));
        await Deny(staff + ReceiptRow(1, "stars", 4));
        await Deny(redeem + ClaimRow(1, "revoked"));
        await Deny(redeem + ClaimRow(1, "superseded", 4));
        await Deny(redeem + RevocationRow(1));
        await Deny(staff + ClaimRow(1, "revoked") + RevocationRow(1).Replace(Member.ToString(), Employee.ToString()));
        await Deny(redeem + ClaimRow(2, "stars"));
        await Deny(redeem + ReceiptRow(1, "stars", 4));
        await Deny(redeem + RatingRow(1));
        await Deny(redeem + Account(1));
        await Deny(staff + RatingRow(1));
        var stars = redeem + ClaimRow(1, "stars") + ReceiptRow(1, "stars", 4);
        await Deny(stars + RatingRow(1, 5));
        await Deny(stars + RatingRow(1, comment: "'synthetic'"));
        await Deny(stars + RatingRow(1, time: At));
        await Deny(stars + RatingRow(1).TrimEnd(';') + " RETURNING score");
        await Deny(stars + RatingRow(2));
        await Atomic(runtime, stars + RatingRow(1), ct);
        Assert.Equal(4, await Read(runtime, redeem, "SELECT score FROM portal.feedback_receipt", ct));
        Assert.Null(await Read(runtime, staff, "SELECT score FROM portal.feedback_receipt", ct));
        Assert.Null(await Read(runtime, Lock(2) + Purpose(2), "SELECT score FROM portal.feedback_receipt", ct));
        foreach (var scope in new[] { staff, redeem })
        {
            Assert.Null(await Read(runtime, scope, "SELECT score FROM portal.case_rating", ct));
            Assert.Null(await Read(runtime, scope, "SELECT user_id FROM portal.case_grant", ct));
            Assert.Null(await Read(runtime, scope, "SELECT digest FROM portal.order_confirmation", ct));
        }

        var own = Setting("tenant_id", Tenant) + Setting("actor_id", Recipient) + Setting("portal", "own");
        var manage = Setting("tenant_id", Tenant) + Setting("actor_id", Actor) +
                     Setting("portal", "manage") + Setting("companies", Company);
        var revoke = $"UPDATE portal.case_grant SET revoked_by='{Actor}',revoked_at=clock_timestamp() WHERE id='{Id(2, 2)}'";
        await Deny(own + Account(3));
        await Deny(Lock(2) + own + Account(3));
        await Deny(Lock(3) + own + Setting("actor_id", Actor) + Account(3));
        await Deny(Lock(3) + own + RatingRow(3));
        await Deny(Lock(3) + manage + Setting("portal", "results") + Account(3));
        await Deny(manage + revoke);
        await Deny(Lock(1) + manage + revoke);
        await Atomic(runtime, Lock(3) + own + Account(3), ct);
        await Atomic(runtime, Lock(2) + manage + revoke, ct);
        Assert.Equal(false, await Read(runtime, Lock(2) + Purpose(2), gate, ct));
        Assert.Null(await Read(runtime, Lock(2) + Purpose(2), invite, ct));
        await Deny(Lock(2) + Purpose(2) + ClaimRow(2, "stars"));
        Assert.Equal(2L, await Scalar(op, "SELECT count(*) FROM portal.case_rating", ct));
        Assert.Equal(1L, await Scalar(op, "SELECT count(*) FROM portal.feedback_receipt", ct));
        await Clean(runtime, ct);

        // Negative control only on a separate nonpooled disposable connection.
        // pg_locks reports a matching session lock exactly like an xact lock.
        // The trusted application must NEVER take this kind of lock.
        await using var probe = new NpgsqlConnection(connection);
        await probe.OpenAsync(ct);
        Assert.False(new NpgsqlConnectionStringBuilder(connection).Pooling);
        await Exec(probe, "SET ROLE craftos_host_runtime; SELECT pg_advisory_lock(1632788097,-1646893919)", ct);
        try
        {
            Assert.Equal(true, await Read(probe, Purpose(1), gate, ct));
            Assert.Equal(true, await Read(probe, Purpose(1), gate, ct));
        }
        finally
        {
            Assert.Equal(true, await Scalar(probe, "SELECT pg_advisory_unlock(1632788097,-1646893919)", CancellationToken.None));
        }
        await Clean(probe, ct);
    }

    internal static async Task Reciprocity(string connection, CancellationToken ct)
    {
        await using var op = new NpgsqlConnection(connection);
        await using var migration = await Migrate(op, null, ct);
        foreach (var n in new[] { 1, 2 })
        {
            await Seed(op, n, ct);
            await Atomic(op, GateRow(n) + InvitationRow(n), ct);
        }
        // Operator controls prove schema enforcement independently of policies.
        var claim = ClaimRow(1, "stars");
        var response = claim + ReceiptRow(1, "stars", 4);
        Task ForeignKey(string sql, string? constraint = null) =>
            Reject("23503", () => Atomic(op, sql, ct), constraint);
        await ForeignKey(RatingRow(1), "fk_rating_feedback_receipt");
        await ForeignKey(response);
        await ForeignKey(response + RatingRow(1, 5), "fk_feedback_receipt_score");
        await ForeignKey(response + RatingRow(1, time: At));
        await ForeignKey(response + Account(1));
        await ForeignKey(response + RatingRow(2));
        await ForeignKey(ClaimRow(1, "skip") + ReceiptRow(1, "skip", null) + RatingRow(1), "fk_rating_feedback_receipt");
        foreach (var score in new int?[] { null, 0, 6 })
            await Reject("23514", () => Atomic(op, claim + ReceiptRow(1, "stars", score), ct), "ck_feedback_receipt_score");
        await Reject("23514", () => Atomic(op, ClaimRow(1, "skip") + ReceiptRow(1, "skip", 4), ct), "ck_feedback_receipt_score");
        await Reject("23514", () => Atomic(op, RatingRow(1, comment: "'synthetic'"), ct), "ck_rating_feedback_origin");
        await Reject("23514", () => Atomic(op, RatingRow(1, origin: "unexpected"), ct), "ck_rating_feedback_origin");
        Assert.Equal(0L, await Scalar(op, "SELECT count(*) FROM portal.feedback_terminal_claim", ct));
        Assert.Equal(0L, await Scalar(op, "SELECT count(*) FROM portal.feedback_receipt", ct));
        Assert.Equal(0L, await Scalar(op, "SELECT count(*) FROM portal.case_rating", ct));
        // Reversed order works only when both sides agree at commit.
        await Atomic(op, RatingRow(1) + response, ct);
        await Atomic(op, ClaimRow(2, "skip") + ReceiptRow(2, "skip", null), ct);
        await Reject("23505", () => Atomic(op, Account(1), ct), "pk_case_rating");
        Assert.Equal(1L, await Scalar(op, "SELECT count(*) FROM portal.case_rating", ct));
    }
}
