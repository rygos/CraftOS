using System.Data.Common;
using CraftOS.CustomerPortal;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Xunit;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.PostgreSql.Tests;

internal static partial class FeedbackAccessChecks
{
    // pg_locks cannot tell a session lock apart from a transaction lock.
    // Verify the actual EF statements as well. Never collect parameter values.
    private sealed class Commands : DbCommandInterceptor
    {
        private readonly List<string> statements = [];
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData data, InterceptionResult<int> result, CancellationToken token = default)
        {
            statements.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData data, InterceptionResult<DbDataReader> result, CancellationToken token = default)
        {
            statements.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command,
            CommandEventData data, InterceptionResult<object> result, CancellationToken token = default)
        {
            statements.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }

        internal void Start()
        {
            Assert.Equal("SET ROLE craftos_host_runtime", Assert.Single(statements));
            statements.Clear();
        }

        internal void Verify(bool anonymous = false, bool rating = false, bool canceled = false)
        {
            var first = Assert.Single(statements, s => s.Contains("advisory", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(statements[0], first);
            Assert.StartsWith("SELECT pg_catalog.pg_advisory_xact_lock(", first);
            Assert.DoesNotContain(';', first);
            Assert.Equal(canceled, statements.Count == 1);
            Assert.DoesNotContain(statements, s => s.Contains("digest", StringComparison.OrdinalIgnoreCase)
                && !s.StartsWith("INSERT INTO portal.feedback_invitation", StringComparison.Ordinal));
            if (anonymous)
            {
                var sql = string.Join('\n', statements);
                Assert.DoesNotContain("RETURNING", sql, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("case_grant", sql, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("FROM portal.case_rating", sql, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(rating, sql.Contains("INSERT INTO portal.case_rating", StringComparison.Ordinal));
            }
            statements.Clear();
        }
    }

    internal static async Task LockCommands(string connection, CancellationToken ct)
    {
        await using var op = new NpgsqlConnection(connection);
        await using var migration = await Migrate(op, null, ct);
        await Seed(op, 1, ct);
        await Seed(op, 2, ct);
        var commands = new Commands();
        await using var db = await Runtime(connection, ct, commands);
        commands.Start();
        var session = Session(db);
        var access = new Access();
        var service = access.Service(db, new FeedbackLinkProcess(TimeProvider.System));
        Task Issue(CancellationToken token) => service.IssueFeedback(Scope(1), Id(11), Digest(1), null, token);
        Task<FeedbackDecision> Submit() => service.RedeemFeedback(Digest(1), Id(12), Disposition.Stars, 4, ct);

        await using (var block = await op.BeginTransactionAsync(ct))
        {
            await Exec(op, Lock(1), ct, block);
            using var interrupted = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var waiting = Issue(interrupted.Token);
            await Blocked(op, block, session.ProcessID, 1, waiting, ct);
            await interrupted.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(5), ct));
            commands.Verify(canceled: true);
            Assert.Equal(0, access.OrderReads);
            await Clean(session, ct);
            await block.RollbackAsync(ct);
        }
        await Issue(ct);
        commands.Verify();
        Assert.Equal(FeedbackDecision.Applied, await Submit());
        commands.Verify(anonymous: true, rating: true);
        Assert.Equal(FeedbackDecision.Repeat, await Submit());
        commands.Verify(anonymous: true);
        await service.RevokeFeedback(Scope(1), await Head(op, 1, ct), Id(14), ct);
        commands.Verify();
        access.SessionUser = Recipient;
        await service.Rate(Tenant, Scope(2).GrantId, new(3, null), ct);
        commands.Verify();
        access.SessionUser = Actor;
        await service.Revoke(Tenant, Customer, Scope(2).OrderId, Scope(2).GrantId, ct);
        commands.Verify();
        await Clean(session, ct);
    }
}
