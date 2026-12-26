using System.Data.Common;
using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Xunit;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.PostgreSql.Tests;

internal static partial class FeedbackAccessChecks
{
    // Observe real PostgreSQL waiters and their lock identity. Do not rely on
    // sleeps to decide ordering, or let a completed/faulted call count as a wait.
    private static async Task Blocked(NpgsqlConnection blocker, NpgsqlTransaction tx, int pid,
        int n, Task pending, CancellationToken ct)
    {
        var (hi, lo) = FeedbackReleaseLock.Key(Tenant, Scope(n).GrantId);
        for (var i = 0; i < 100 && !pending.IsCompleted; i++)
        {
            if (Equals(true, await Scalar(blocker, $"""
                SELECT pg_backend_pid()=ANY(pg_blocking_pids({pid})) AND EXISTS (
                    SELECT FROM pg_locks WHERE locktype='advisory' AND mode='ExclusiveLock' AND NOT granted
                    AND pid={pid} AND objsubid=2 AND classid::bigint={unchecked((uint)hi)} AND objid::bigint={unchecked((uint)lo)})
                """, ct, tx))) return;
            await Task.Delay(20, ct);
        }
        if (pending.IsCompleted) await pending;
        Assert.Fail("Expected a blocked transaction on the exact release.");
    }

    private static async Task Queue(NpgsqlConnection blocker, int n,
        NpgsqlConnection first, Func<Task> one, NpgsqlConnection second, Func<Task> two, CancellationToken ct,
        Action? beforeRelease = null)
    {
        Assert.NotEqual(first.ProcessID, second.ProcessID);
        await using var tx = await blocker.BeginTransactionAsync(ct);
        await Exec(blocker, "SET LOCAL ROLE craftos_host_runtime;" + Lock(n), ct, tx);
        var a = one();
        await Blocked(blocker, tx, first.ProcessID, n, a, ct);
        var b = two();
        await Blocked(blocker, tx, second.ProcessID, n, b, ct);
        beforeRelease?.Invoke();
        if (n % 2 == 0) await tx.RollbackAsync(ct);
        else await tx.CommitAsync(ct);
        await Task.WhenAll(a, b).WaitAsync(TimeSpan.FromSeconds(15), ct);
        await Clean(first, ct);
        await Clean(second, ct);
    }

    internal static async Task Concurrency(string connection, CancellationToken ct)
    {
        await using var op = new NpgsqlConnection(connection);
        await using var migration = await Migrate(op, null, ct);
        await using var dbA = await Runtime(connection, ct);
        await using var dbB = await Runtime(connection, ct);
        var a = Session(dbA);
        var b = Session(dbB);
        var accessA = new Access();
        var accessB = new Access();
        var process = new FeedbackLinkProcess(TimeProvider.System);
        var left = accessA.Service(dbA, process);
        var right = accessB.Service(dbB, process);
        for (var n = 1; n <= 14; n++)
        {
            await Seed(op, n, ct);
            if (n <= 8) await left.IssueFeedback(Scope(n), Id(11, n), Digest(n), null, ct);
        }

        // Real competing sessions: independent releases proceed. A rollback
        // releases the first even while the second transaction remains open.
        await using (var first = await a.BeginTransactionAsync(ct))
        await using (var second = await b.BeginTransactionAsync(ct))
        {
            await Exec(a, Lock(1), ct, first);
            Assert.Equal(false, await Scalar(b, "SELECT pg_try_advisory_xact_lock(1632788097,-1646893919)", ct, second));
            Assert.Equal(true, await Scalar(b, "SELECT pg_try_advisory_xact_lock(-942502353,1697478929)", ct, second));
            var waiting = Exec(b, Lock(1), ct, second);
            await Blocked(a, first, b.ProcessID, 1, waiting, ct);
            await first.RollbackAsync(ct);
            await waiting.WaitAsync(TimeSpan.FromSeconds(5), ct);
            await second.CommitAsync(ct);
        }
        await Clean(a, ct);
        await Clean(b, ct);

        Task Rate(int n) => left.Rate(Tenant, Scope(n).GrantId, new(3, "synthetic"), ct);
        async Task Respond(CaseService service, int n, FeedbackDecision expected, int? score = 5) =>
            Assert.Equal(expected, await service.RedeemFeedback(Digest(n), Id(12, n),
                score is null ? Disposition.Skip : Disposition.Stars, score, ct));
        Task Withdraw(int n) => left.Revoke(Tenant, Customer, Scope(n).OrderId, Scope(n).GrantId, ct);
        Task Issue(CaseService service, int n, int digest) =>
            service.IssueFeedback(Scope(n), Id(11, digest), Digest(digest), null, ct);

        accessA.SessionUser = Recipient;
        await Queue(op, 1, a, () => Rate(1), b, () => Respond(right, 1, FeedbackDecision.Denied), ct);
        await Respond(right, 1, FeedbackDecision.Denied);
        await Queue(op, 2, b, () => Respond(right, 2, FeedbackDecision.Applied), a,
            () => Refuse(CustomerError.Conflict, () => Rate(2)), ct);
        accessA.SessionUser = Actor;
        await Queue(op, 3, a, () => Respond(left, 3, FeedbackDecision.Applied),
            b, () => Respond(right, 3, FeedbackDecision.Repeat), ct);
        await Queue(op, 4, a, () => Respond(left, 4, FeedbackDecision.Applied, null),
            b, () => Respond(right, 4, FeedbackDecision.Denied), ct);

        var fifth = await Head(op, 5, ct);
        var sixth = await Head(op, 6, ct);
        await Queue(op, 5, a, () => left.RevokeFeedback(Scope(5), fifth, Id(14, 5), ct),
            b, () => Respond(right, 5, FeedbackDecision.Denied), ct);
        await Queue(op, 6, b, () => Respond(right, 6, FeedbackDecision.Applied),
            a, () => left.RevokeFeedback(Scope(6), sixth, Id(14, 6), ct), ct);
        await Respond(right, 6, FeedbackDecision.Denied);
        var before = accessA.OrderReads;
        await Queue(op, 7, a, () => Withdraw(7), b, () => Respond(right, 7, FeedbackDecision.Denied), ct,
            () => Assert.Equal(before, accessA.OrderReads));
        await Queue(op, 8, b, () => Respond(right, 8, FeedbackDecision.Applied), a, () => Withdraw(8), ct);
        await Respond(right, 8, FeedbackDecision.Denied);

        before = accessA.OrderReads;
        await Queue(op, 9, a, () => Issue(left, 9, 9),
            b, () => Refuse(CustomerError.Conflict, () => Issue(right, 9, 19)), ct, () =>
            {
                Assert.False(accessA.Held);
                Assert.False(accessB.Held);
                Assert.Equal(before, accessA.OrderReads);
            });
        await Queue(op, 10, a, () => Withdraw(10),
            b, () => Refuse(CustomerError.NotFound, () => Issue(right, 10, 10)), ct);
        // Existing Serializable withdrawal has a pre-wait snapshot. A
        // concurrent first gate makes its FK cascade fail with 40001. Keep
        // the conflict visible, burn locally and require an explicit retry.
        // The lock ends at database commit. Force BOTH orderings of the
        // subsequent local confirmation relative to release retirement.
        var confirmed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        accessA.BeforeOrder = confirmed.Task;
        await Queue(op, 11, b, async () =>
        {
            await Issue(right, 11, 11);
            confirmed.SetResult();
        }, a, () => Refuse(CustomerError.Conflict, () => Withdraw(11)), ct);
        accessA.BeforeOrder = Task.CompletedTask;
        var retired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        accessB.AfterEmployeeAction = retired.Task;
        await Queue(op, 14, b, () => Refuse(CustomerError.Conflict, () => Issue(right, 14, 14)), a, async () =>
        {
            await Refuse(CustomerError.Conflict, () => Withdraw(14));
            retired.SetResult();
        }, ct);
        accessB.AfterEmployeeAction = Task.CompletedTask;
        foreach (var n in new[] { 11, 14 })
        {
            Assert.Equal(true, await Scalar(op, $"""
                SELECT g.revoked_at IS NULL AND f.active AND i.revision=1 FROM portal.case_grant g
                JOIN portal.feedback_release_gate f ON f.tenant_id=g.tenant_id AND f.grant_id=g.id
                JOIN portal.feedback_invitation i ON i.tenant_id=g.tenant_id AND i.grant_id=g.id
                WHERE g.id='{Id(2, n)}'
                """, ct));
            Assert.Null(process.Resolve(Digest(n)));
            await Respond(right, n, FeedbackDecision.Denied);
            await Withdraw(n);
            await Respond(right, n, FeedbackDecision.Denied);
        }
        accessB.SessionUser = Recipient;
        Task Account(int n) => right.Rate(Tenant, Scope(n).GrantId, new(3, null), ct);
        await Queue(op, 12, a, () => Withdraw(12), b,
            () => Refuse(CustomerError.Conflict, () => Account(12)), ct);
        await Refuse(CustomerError.NotFound, () => Account(12));
        await Queue(op, 13, b, () => Account(13), a, () => Withdraw(13), ct);
        await Refuse(CustomerError.NotFound, () => Account(13));

        Assert.Equal(11L, await Scalar(op, "SELECT count(*) FROM portal.feedback_invitation", ct));
        Assert.Equal(4L, await Scalar(op, "SELECT count(*) FROM portal.feedback_release_gate WHERE NOT active", ct));
        Assert.Equal(2L, await Scalar(op, "SELECT count(*) FROM portal.feedback_revocation", ct));
        Assert.Equal(6L, await Scalar(op, "SELECT count(*) FROM portal.feedback_terminal_claim", ct));
        Assert.Equal(5L, await Scalar(op, "SELECT count(*) FROM portal.feedback_receipt", ct));
        Assert.Equal(6L, await Scalar(op, "SELECT count(*) FROM portal.case_rating", ct));
        Assert.Equal(true, await Scalar(op, $"""
            SELECT (SELECT feedback_origin='account-session' AND score=3 FROM portal.case_rating WHERE grant_id='{Id(2)}')
               AND NOT EXISTS (SELECT FROM portal.feedback_receipt WHERE grant_id='{Id(2)}')
               AND (SELECT outcome='skip' AND score IS NULL FROM portal.feedback_receipt WHERE grant_id='{Id(2, 4)}')
               AND NOT EXISTS (SELECT FROM portal.case_rating WHERE grant_id='{Id(2, 4)}')
               AND NOT EXISTS (SELECT FROM portal.case_rating WHERE grant_id='{Id(2, 12)}')
               AND (SELECT feedback_origin='account-session' FROM portal.case_rating WHERE grant_id='{Id(2, 13)}')
               AND (SELECT count(*)=4 FROM portal.feedback_receipt c
                    JOIN portal.case_rating r USING(tenant_id,grant_id)
                    WHERE r.feedback_origin='feedback-link' AND r.score=5 AND r.score=c.score AND r.submitted_at=c.recorded_at)
            """, ct));
    }

    // Simulate a known rollback and an unacknowledged successful commit
    // without disabling a real database check or changing application paths.
    private sealed class CommitFault : DbTransactionInterceptor
    {
        internal bool Before;
        internal bool After;

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (Before) { Before = false; throw new IOException("Synthetic pre-commit interruption."); }
            return ValueTask.FromResult(result);
        }

        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (After) { After = false; throw new IOException("Synthetic post-commit interruption."); }
            return Task.CompletedTask;
        }
    }

    internal static async Task RollbackAndPooling(string connection, CancellationToken ct)
    {
        await using var op = new NpgsqlConnection(connection);
        await using var migration = await Migrate(op, null, ct);
        for (var n = 1; n <= 7; n++) await Seed(op, n, ct);
        var settings = new NpgsqlConnectionStringBuilder(connection)
        {
            Pooling = true, MaxPoolSize = 1, ApplicationName = "synthetic-feedback-pool-" + Guid.NewGuid().ToString("N")
        };
        var fault = new CommitFault();
        var process = new FeedbackLinkProcess(TimeProvider.System);
        int pid;
        await using (var db = await Runtime(settings.ConnectionString, ct, fault))
        {
            var session = Session(db);
            pid = session.ProcessID;
            var access = new Access();
            var service = access.Service(db, process);
            Task Issue(int n) => service.IssueFeedback(Scope(n), Id(11, n), Digest(n), null, ct);
            Task<FeedbackDecision> Submit(int n) =>
                service.RedeemFeedback(Digest(n), Id(12, n), Disposition.Stars, 5, ct);
            fault.Before = true;
            await Assert.ThrowsAsync<IOException>(() => Issue(1));
            await Clean(session, ct);
            Assert.Equal(0L, await Scalar(op, "SELECT count(*) FROM portal.feedback_release_gate", ct));
            await Refuse(CustomerError.Conflict, () => Issue(1));
            Assert.Equal(FeedbackDecision.Denied, await Submit(1));
            fault.After = true;
            await Assert.ThrowsAsync<IOException>(() => Issue(2));
            Assert.Equal(1L, await Scalar(op, "SELECT count(*) FROM portal.feedback_invitation", ct));
            Assert.Equal(FeedbackDecision.Denied, await Submit(2));
            await Clean(session, ct);
            await Issue(3);
            fault.Before = true;
            await Assert.ThrowsAsync<IOException>(() => Submit(3));
            Assert.Equal(FeedbackDecision.Denied, await Submit(3));
            Assert.Equal(0L, await Scalar(op, "SELECT count(*) FROM portal.feedback_receipt", ct));
            Assert.Equal(0L, await Scalar(op, "SELECT count(*) FROM portal.case_rating", ct));
            await Clean(session, ct);
            await Issue(4);
            fault.After = true;
            await Assert.ThrowsAsync<IOException>(() => Submit(4));
            Assert.Equal(FeedbackDecision.Repeat, await Submit(4));
            Assert.Equal(1L, await Scalar(op, "SELECT count(*) FROM portal.case_rating", ct));
            await Clean(session, ct);
            fault.Before = true;
            await Assert.ThrowsAsync<IOException>(() => service.Revoke(Tenant, Customer, Scope(4).OrderId, Scope(4).GrantId, ct));
            Assert.Equal(FeedbackDecision.Denied, await Submit(4));
            Assert.Equal(0L, await Scalar(op, "SELECT count(*) FROM portal.feedback_release_gate WHERE NOT active", ct));
            await Clean(session, ct);
            var tiny = access.Service(db, new FeedbackLinkProcess(TimeProvider.System, 1));
            await tiny.IssueFeedback(Scope(5), Id(11, 5), Digest(5), null, ct);
            await Refuse(CustomerError.Conflict, () => tiny.IssueFeedback(Scope(6), Id(11, 6), Digest(6), null, ct));
            Assert.Equal(4L, await Scalar(op, "SELECT count(*) FROM portal.feedback_release_gate", ct));
            await Clean(session, ct);

            // The employee callback has awaited CommitAsync. Verify visibility
            // on a separate connection before cancelling on the return path.
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var committed = Guid.Empty;
            access.AfterPortalCommit = async () =>
            {
                committed = await Head(op, 7, ct);
                Assert.Null(process.Resolve(Digest(7)));
                Assert.False(stop.IsCancellationRequested);
                stop.Cancel();
            };
            var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.IssueFeedback(Scope(7), Id(11, 7), Digest(7), null, stop.Token));
            Assert.Equal(stop.Token, cancelled.CancellationToken);
            Assert.NotEqual(Guid.Empty, committed);
            Assert.Equal(committed, await Head(op, 7, ct));
            Assert.False(access.Held);
            Assert.Null(process.Resolve(Digest(7)));
            Assert.Equal(FeedbackDecision.Denied, await Submit(7));
            await Clean(session, ct);
        }
        // Check the same backend before Npgsql's pool reset can hide a
        // leaked session lock, then actually check it out again.
        Assert.Equal(false, await Scalar(op,
            $"SELECT EXISTS (SELECT FROM pg_locks WHERE pid={pid} AND locktype='advisory')", ct));
        await using var again = new NpgsqlConnection(settings.ConnectionString);
        await again.OpenAsync(ct);
        Assert.Equal(pid, again.ProcessID);
        await Clean(again, ct);
        NpgsqlConnection.ClearPool(again);
    }
}
