using System.Data;
using CraftOS.CustomerPortal;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.PostgreSql.Tests;

internal static partial class FeedbackAccessChecks
{
    // SQL contract only. No archive, Host authorization or process restart
    // is claimed here. All drift is injected by the disposable test operator
    // in transactions that never commit.
    internal static async Task RecoveryProfile(string connection, CancellationToken ct)
    {
        using var resource = typeof(FeedbackAccessChecks).Assembly.GetManifestResourceStream("feedback_active.sql");
        using var reader = new StreamReader(Assert.IsAssignableFrom<Stream>(resource));
        var probe = await reader.ReadToEndAsync(ct);
        await using var op = new NpgsqlConnection(connection);
        await using var migration = await Migrate(op, Prior, ct);
        await CatalogRejected("");
        await Exec(op, "SET ROLE craftos_portal_owner", ct);
        await migration.Database.MigrateAsync(Current, ct);
        await Exec(op, "RESET ROLE", ct);
        await Healthy();
        await using (var tx = await op.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct))
        {
            await Exec(op, "SET TRANSACTION READ ONLY; SET LOCAL ROLE craftos_host_runtime", ct, tx);
            await Reject("42501", () => Scalar(op, probe, ct, tx));
            await tx.RollbackAsync(ct);
        }

        for (var n = 1; n <= 7; n++) await Seed(op, n, ct);
        var ids = new Guid[7];
        await using (var db = await Runtime(connection, ct))
        {
            var cases = new Access().Service(db, new FeedbackLinkProcess(TimeProvider.System));
            for (var n = 1; n <= 6; n++)
                ids[n] = await cases.IssueFeedback(Scope(n), Id(11, n), Digest(n), null, ct);
            await Healthy();
            Assert.Equal(FeedbackDecision.Applied, await cases.RedeemFeedback(Digest(2), Id(12, 2), Disposition.Stars, 4, ct));
            Assert.Equal(FeedbackDecision.Applied, await cases.RedeemFeedback(Digest(3), Id(12, 3), Disposition.Skip, null, ct));
            await cases.RevokeFeedback(Scope(4), ids[4], Id(12, 4), ct);
            await cases.Revoke(Tenant, Customer, Scope(5).OrderId, Scope(5).GrantId, ct);
            await Healthy();
            await cases.RevokeFeedback(Scope(2), ids[2], Id(13, 2), ct);
            await cases.RevokeFeedback(Scope(3), ids[3], Id(13, 3), ct);
        }
        await using (var db = await Runtime(connection, ct))
        {
            var access = new Access();
            var cases = access.Service(db, new FeedbackLinkProcess(TimeProvider.System));
            await cases.IssueFeedback(Scope(6), Id(11, 16), Digest(16), ids[6], ct);
            Assert.Equal(FeedbackDecision.Applied, await cases.RedeemFeedback(Digest(16), Id(12, 6), Disposition.Stars, 5, ct));
            access.SessionUser = Recipient;
            await cases.Rate(Tenant, Scope(3).GrantId, new(3, "account after skip"), ct);
            await cases.Rate(Tenant, Scope(7).GrantId, new(2, null), ct);
        }
        await Healthy();

        var before = await Scalar(op, History, ct);
        var ratings = await Scalar(op, Original, ct);
        foreach (var change in new[]
        {
            "ALTER ROLE craftos_host_runtime INHERIT",
            "REVOKE craftos_portal_owner FROM craftos_host_migrator",
            "GRANT SELECT (digest) ON portal.feedback_invitation TO craftos_host_runtime",
            "GRANT UPDATE (score) ON portal.feedback_receipt TO craftos_host_runtime",
            "GRANT SELECT (active) ON portal.feedback_release_gate TO craftos_host_runtime WITH GRANT OPTION",
            "ALTER POLICY feedback_gate_read ON portal.feedback_release_gate USING (true)",
            "ALTER POLICY feedback_rating_add ON portal.case_rating WITH CHECK (true)",
            "ALTER POLICY authorized_edit ON portal.case_rating USING (true)",
            "ALTER TABLE portal.feedback_receipt NO FORCE ROW LEVEL SECURITY",
            "ALTER TABLE portal.feedback_revocation DISABLE TRIGGER ALL",
            "ALTER TABLE portal.feedback_receipt ALTER CONSTRAINT fk_feedback_receipt_score NOT DEFERRABLE",
            """
            CREATE SCHEMA feedback_peer;
            CREATE TABLE feedback_peer.feedback_release_gate (LIKE portal.feedback_release_gate INCLUDING ALL);
            INSERT INTO feedback_peer.feedback_release_gate SELECT * FROM portal.feedback_release_gate;
            ALTER TABLE portal.feedback_invitation DROP CONSTRAINT fk_feedback_invitation_gate,
                ADD CONSTRAINT fk_feedback_invitation_gate FOREIGN KEY (tenant_id,grant_id,company_id,customer_id,order_id)
                REFERENCES feedback_peer.feedback_release_gate(tenant_id,grant_id,company_id,customer_id,order_id)
                ON DELETE RESTRICT;
            """,
            "ALTER TABLE portal.feedback_invitation DROP CONSTRAINT fk_feedback_invitation_gate, " +
                "ADD CONSTRAINT fk_feedback_invitation_gate FOREIGN KEY (tenant_id,grant_id,company_id,customer_id,order_id) " +
                "REFERENCES portal.case_grant(tenant_id,id,company_id,customer_id,order_id) ON DELETE RESTRICT",
            "ALTER TABLE portal.case_rating ALTER CONSTRAINT fk_rating_feedback_receipt NOT DEFERRABLE",
            "ALTER TABLE portal.feedback_receipt DROP CONSTRAINT ck_feedback_receipt_score," +
                " ADD CONSTRAINT ck_feedback_receipt_score CHECK (score BETWEEN 1 AND 6)",
            "ALTER TABLE portal.feedback_receipt RENAME CONSTRAINT ak_feedback_receipt_score TO substitute",
            "ALTER FUNCTION portal.runtime_grants_ok() VOLATILE",
            $"UPDATE portal.__ef_migrations_history SET \"MigrationId\"='20261226013500_Substitute' WHERE \"MigrationId\"='{Current}'",
        })
            await CatalogRejected(change);

        // Immediate constraints remain enabled. A deferred FK mismatch is
        // deliberately observed before rollback, never persisted. The two
        // simultaneous score changes keep both FKs valid but corrupt the
        // original response fingerprint.
        foreach (var change in new[]
        {
            $"DELETE FROM portal.feedback_invitation WHERE invitation_id='{ids[1]}'",
            $"UPDATE portal.case_rating SET grant_id='{Id(2, 1)}' WHERE grant_id='{Id(2, 2)}'",
            $"UPDATE portal.case_rating SET feedback_origin='account-session' WHERE grant_id='{Id(2, 2)}'",
            $"UPDATE portal.case_rating SET feedback_origin='feedback-link' WHERE grant_id='{Id(2, 7)}'",
            $"UPDATE portal.case_rating SET feedback_origin='feedback-link',comment=NULL WHERE grant_id='{Id(2, 3)}'",
            $"UPDATE portal.case_rating SET submitted_at=submitted_at+interval '1 microsecond' WHERE grant_id='{Id(2, 2)}'",
            $"UPDATE portal.case_rating SET score=1 WHERE grant_id='{Id(2, 2)}'",
            $"UPDATE portal.feedback_receipt SET score=2 WHERE invitation_id='{ids[2]}';" +
                $"UPDATE portal.case_rating SET score=2 WHERE grant_id='{Id(2, 2)}'; SET CONSTRAINTS ALL IMMEDIATE",
            $"UPDATE portal.feedback_receipt SET fingerprint=decode(repeat('00',32),'hex') WHERE invitation_id='{ids[3]}'",
            $"UPDATE portal.feedback_terminal_claim SET request_id='{Id(14)}' WHERE invitation_id='{ids[3]}'",
            $"UPDATE portal.feedback_revocation SET claim_request_id='{Id(14)}' WHERE invitation_id='{ids[2]}'",
            $"UPDATE portal.feedback_invitation SET issue_request_id='{Id(14)}' WHERE revision=2",
            $"UPDATE portal.feedback_terminal_claim SET successor_invitation_id='{ids[1]}' WHERE kind='superseded'",
        })
        {
            await using var tx = await op.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            await Exec(op, change, ct, tx);
            Assert.Equal(false, await Scalar(op, probe, ct, tx));
            await tx.RollbackAsync(ct);
        }
        await Healthy();
        Assert.Equal(before, await Scalar(op, History, ct));
        Assert.Equal(ratings, await Scalar(op, Original, ct));

        async Task Healthy()
        {
            await using var tx = await op.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            await Exec(op, "SET TRANSACTION READ ONLY", ct, tx);
            Assert.Equal(true, await Scalar(op, probe, ct, tx));
            await tx.RollbackAsync(ct);
        }

        async Task CatalogRejected(string change)
        {
            await using var tx = await op.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            if (change.Length > 0) await Exec(op, change, ct, tx);
            await Reject("P0001", () => Scalar(op, probe, ct, tx));
            await tx.RollbackAsync(ct);
        }
    }
}
