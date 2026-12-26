using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal;
using Npgsql;
using Xunit;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.PostgreSql.Tests;

// Synthetic upstream Access and deterministic test digests from the native
// tests. Every invocation owns one process, one empty register and only the
// normal runtime login. No bearer, actor, scope, SQL or credential arguments.
internal static partial class FeedbackAccessChecks
{
    private static async Task<int> Main()
    {
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(7));
            await Execute(deadline.Token);
            Console.WriteLine("done");
            return 0;
        }
        catch
        {
            // No exception text, assertion values or driver diagnostics.
            return 1;
        }
    }

    private static async Task Execute(CancellationToken ct)
    {
        Assert.Null(Environment.GetEnvironmentVariable("CRAFTOS_DB_MIGRATION_FILE"));
        Assert.Null(Environment.GetEnvironmentVariable("PGPASSWORD"));
        const string file = ".craftos-dev/host-runtime.conn";
        var connection = new NpgsqlConnectionStringBuilder((await File.ReadAllTextAsync(file, ct)).Trim())
        {
            Pooling = false, IncludeErrorDetail = false, CommandTimeout = 15
        };
        Assert.Equal("127.0.0.1", connection.Host);
        Assert.Equal("craftos", connection.Database);
        Assert.Equal("craftos_host_runtime", connection.Username);
        await using var db = await Runtime(connection.ConnectionString, ct);
        var session = Session(db);
        await Clean(session, ct);
        Assert.Equal(true, await Scalar(session, """
            SELECT session_user = current_user AND current_user = 'craftos_host_runtime'
              AND NOT (rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb OR rolreplication OR rolinherit)
              AND NOT pg_has_role(current_user,'craftos_portal_owner','MEMBER')
              AND current_setting('server_version_num') = '180007'
            FROM pg_roles WHERE rolname = current_user
            """, ct));
        var access = new Access();
        var register = new FeedbackLinkProcess(TimeProvider.System);
        var cases = access.Service(db, register);
        Task<FeedbackDecision> Answer(int number) => cases.RedeemFeedback(Digest(number), Id(12, number),
            number is 2 or 6 ? Disposition.Skip : Disposition.Stars, number switch
            {
                2 or 6 => null, 1 => 1, 5 => 5, 108 => 3, _ => 4
            }, ct);

        async Task DenyOld()
        {
            foreach (var number in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 109 })
            {
                Assert.Null(register.Resolve(Digest(number)));
                Assert.Equal(FeedbackDecision.Denied, await Answer(number));
                Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(
                    Digest(number), Guid.NewGuid(), Disposition.Stars, 2, ct));
            }
        }

        switch (await Console.In.ReadLineAsync(ct))
        {
            case "first":
                await cases.IssueFeedback(Scope(9), Id(11, 9), Digest(9), null, ct);
                Assert.NotNull(register.Resolve(Digest(9)));
                break;
            case "writer":
                var previous = Guid.ParseExact((await Console.In.ReadLineAsync(ct))!, "D");
                Assert.Equal(FeedbackDecision.Denied, await Answer(9));
                await cases.IssueFeedback(Scope(9), Id(11, 109), Digest(109), previous, ct);
                var invitations = new Dictionary<int, Guid>();
                for (var n = 1; n <= 8; n++)
                    invitations[n] = await cases.IssueFeedback(Scope(n), Id(11, n), Digest(n), null, ct);
                Assert.Equal(FeedbackDecision.Applied, await Answer(5));
                Assert.Equal(FeedbackDecision.Applied, await Answer(6));
                await cases.RevokeFeedback(Scope(7), invitations[7], Id(14, 7), ct);
                Assert.Equal(FeedbackDecision.Denied, await Answer(7));
                foreach (var n in new[] { 1, 2, 3, 4, 8, 109 }) Assert.NotNull(register.Resolve(Digest(n)));
                await Clean(session, ct);
                Console.WriteLine("ready-A");
                Assert.Equal("sealed-A", await Console.In.ReadLineAsync(ct));
                Assert.Equal(FeedbackDecision.Applied, await Answer(1));
                Assert.Equal(FeedbackDecision.Applied, await Answer(2));
                await cases.RevokeFeedback(Scope(3), invitations[3], Id(14, 3), ct);
                await cases.Revoke(Tenant, Customer, Scope(4).OrderId, Scope(4).GrantId, ct);
                await cases.RevokeFeedback(Scope(5), invitations[5], Id(14, 5), ct);
                access.SessionUser = Recipient;
                await cases.Rate(Tenant, Scope(6).GrantId, new(2, null), ct);
                access.SessionUser = Actor;
                foreach (var n in new[] { 1, 2, 6 }) Assert.Equal(FeedbackDecision.Repeat, await Answer(n));
                foreach (var n in new[] { 3, 4, 5, 7, 9 }) Assert.Equal(FeedbackDecision.Denied, await Answer(n));
                Assert.NotNull(register.Resolve(Digest(8)));
                Assert.NotNull(register.Resolve(Digest(109)));
                await Clean(session, ct);
                Console.WriteLine("ready-B");
                Assert.Equal("sealed-B", await Console.In.ReadLineAsync(ct));
                break;
            case "verify":
                await DenyOld();
                Assert.Equal(FeedbackDecision.Denied, await Answer(108));
                break;
            case "replace-known-open":
                await DenyOld();
                var old = Guid.ParseExact((await Console.In.ReadLineAsync(ct))!, "D");
                var staff = access.Staff;
                access.Staff = staff with { Effective = Rights.Skip(1).ToArray() };
                await Refuse(CustomerError.Forbidden, () =>
                    cases.IssueFeedback(Scope(8), Id(11, 208), Digest(208), old, ct));
                access.Staff = staff;
                var reads = access.OrderReads;
                var fresh = await cases.IssueFeedback(Scope(8), Id(11, 108), Digest(108), old, ct);
                Assert.NotEqual(old, fresh);
                Assert.True(access.OrderReads > reads);
                Assert.Equal(FeedbackDecision.Applied, await Answer(108));
                Assert.Equal(FeedbackDecision.Repeat, await Answer(108));
                Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(
                    Digest(108), Guid.NewGuid(), Disposition.Stars, 3, ct));
                await DenyOld();
                break;
            default:
                throw new InvalidOperationException();
        }
        Assert.False(access.Held);
        await Clean(session, ct);
    }
}
