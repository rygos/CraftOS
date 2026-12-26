using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal;
using Npgsql;
using Xunit;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.PostgreSql.Tests;

internal static partial class FeedbackAccessChecks
{
    private sealed class ProcessClock : TimeProvider
    {
        internal DateTimeOffset? FixedUtc;
        internal long Elapsed;
        public override DateTimeOffset GetUtcNow() => FixedUtc ?? DateTimeOffset.UtcNow;
        public override long GetTimestamp() => Elapsed;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    }

    internal static async Task Expiration(string connection, CancellationToken ct)
    {
        await using var op = new NpgsqlConnection(connection);
        await using var migration = await Migrate(op, null, ct);
        await using var db = await Runtime(connection, ct);
        var access = new Access();
        var clock = new ProcessClock();
        var service = access.Service(db, new FeedbackLinkProcess(clock));
        Task Issue(int n) => service.IssueFeedback(Scope(n), Id(11, n), Digest(n), null, ct);
        Task<FeedbackDecision> Submit(int n) =>
            service.RedeemFeedback(Digest(n), Id(12, n), Disposition.Stars, 2, ct);
        for (var n = 1; n <= 6; n++) await Seed(op, n, ct);

        await Issue(1);
        await Issue(2);
        Assert.Equal(FeedbackDecision.Applied, await Submit(1));
        clock.Elapsed = Lifetime.Ticks;
        Assert.Equal(FeedbackDecision.Denied, await Submit(1));
        Assert.Equal(FeedbackDecision.Denied, await Submit(2));
        clock.Elapsed = 0;
        await Refuse(CustomerError.Conflict, () => Issue(3));
        Assert.Equal(FeedbackDecision.Denied, await Submit(2));

        clock = new ProcessClock();
        service = access.Service(db, new FeedbackLinkProcess(clock));
        Assert.Equal(FeedbackDecision.Denied, await Submit(1));
        Assert.Equal(FeedbackDecision.Denied, await Submit(2));
        await Issue(3);
        clock.FixedUtc = Assert.IsType<DateTime>(await Scalar(op,
            $"SELECT expires_at FROM portal.feedback_invitation WHERE grant_id='{Id(2, 3)}'", ct));
        Assert.Equal(FeedbackDecision.Denied, await Submit(3));
        clock.FixedUtc = null;
        Assert.Equal(FeedbackDecision.Denied, await Submit(3));

        clock = new ProcessClock();
        service = access.Service(db, new FeedbackLinkProcess(clock));
        await Issue(4);
        await Issue(5);
        clock.FixedUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
        Assert.Equal(FeedbackDecision.Denied, await Submit(4));
        clock.FixedUtc = null;
        Assert.Equal(FeedbackDecision.Denied, await Submit(5));
        await Refuse(CustomerError.Conflict, () => Issue(6));
        Assert.Equal(5L, await Scalar(op, "SELECT count(*) FROM portal.feedback_invitation", ct));
        Assert.Equal(1L, await Scalar(op, "SELECT count(*) FROM portal.feedback_terminal_claim", ct));
        Assert.Equal(1L, await Scalar(op, "SELECT count(*) FROM portal.feedback_receipt", ct));
        Assert.Equal(1L, await Scalar(op, "SELECT count(*) FROM portal.case_rating", ct));
        await Clean(Session(db), ct);
    }

    internal static async Task Authorization(string connection, CancellationToken ct)
    {
        await using var op = new NpgsqlConnection(connection);
        await using var migration = await Migrate(op, null, ct);
        await using var db = await Runtime(connection, ct);
        var access = new Access();
        var process = new FeedbackLinkProcess(TimeProvider.System);
        var cases = access.Service(db, process);
        await Seed(op, 1, ct);
        var scope = Scope(1);
        var staff = access.Staff;
        var current = access.CustomerAccess;
        Task Issue() => cases.IssueFeedback(scope, Id(11), Digest(1), null, ct);
        await Refuse(CustomerError.Forbidden, () => new CaseService(db, access, access, access, null!, null!)
            .IssueFeedback(scope, Id(11), Digest(1), null, ct));
        foreach (var missing in Rights)
        {
            access.Staff = staff with { Effective = Rights.Except([missing]).ToArray() };
            await Refuse(CustomerError.Forbidden, Issue);
        }
        foreach (var invalid in new[]
        {
            staff with { Creator = true }, staff with { Active = false }, staff with { EmployeeId = Guid.Empty },
            staff with { EmployeeMembershipId = Guid.NewGuid() }, staff with { MembershipId = Guid.Empty },
            staff with { UserId = Guid.NewGuid() }, staff with { CompanyId = Guid.NewGuid() },
            staff with { TenantId = Guid.NewGuid() }
        })
        {
            access.Staff = invalid;
            await Refuse(CustomerError.Forbidden, Issue);
        }
        access.Staff = staff;
        access.SessionUser = Guid.Empty;
        await Refuse(CustomerError.Forbidden, Issue);
        access.SessionUser = Actor;
        access.Enabled = false;
        await Refuse(CustomerError.Forbidden, Issue);
        access.Enabled = true;
        Assert.Equal(0, access.OrderReads);
        access.WrongOrder = Guid.NewGuid();
        await Refuse(CustomerError.NotFound, Issue);
        access.WrongOrder = null;
        access.Archived = true;
        await Refuse(CustomerError.NotFound, Issue);
        access.Archived = false;
        var rights = current.Rights;
        foreach (var invalid in new[]
        {
            current with { Creator = true }, current with { ActorId = Recipient },
            current with { TenantId = Guid.NewGuid() }, current with { MembershipId = Guid.NewGuid() },
            current with { Companies = [] }, current with { Companies = [..current.Companies, ..current.Companies] },
            current with { Rights = rights with { Activity = rights.Activity with { ShareCase = false } } },
            current with { Rights = rights with { Activity = rights.Activity with { ReadOrders = false } } },
            current with { Rights = rights with { Activity = rights.Activity with { ReadFeedback = false } } }
        })
        {
            access.CustomerAccess = invalid;
            await Refuse(CustomerError.Forbidden, Issue);
        }
        access.CustomerAccess = current;
        await Refuse(CustomerError.NotFound, () =>
            cases.IssueFeedback(scope with { OrderId = Guid.NewGuid() }, Id(11), Digest(1), null, ct));
        await Refuse(CustomerError.NotFound, () =>
            cases.IssueFeedback(scope with { GrantId = Guid.NewGuid() }, Id(11), Digest(1), null, ct));
        await Refuse(CustomerError.NotFound, () =>
            cases.IssueFeedback(scope with { CustomerId = Guid.NewGuid() }, Id(11), Digest(1), null, ct));
        await Refuse(CustomerError.Invalid, () =>
            cases.IssueFeedback(scope, Id(11), new byte[31], null, ct));
        Assert.False(access.Held);
        Assert.Equal(0L, await Scalar(op, "SELECT count(*) FROM portal.feedback_release_gate", ct));
        await Issue();
        var invitation = await Head(op, 1, ct);
        foreach (var missing in Rights)
        {
            access.Staff = staff with { Effective = Rights.Except([missing]).ToArray() };
            await Refuse(CustomerError.Forbidden, () => cases.RevokeFeedback(scope, invitation, Guid.NewGuid(), ct));
        }
        access.Staff = staff;
        await Refuse(CustomerError.NotFound, () => cases.RevokeFeedback(scope, Guid.NewGuid(), Guid.NewGuid(), ct));
        Assert.Equal(0L, await Scalar(op, "SELECT count(*) FROM portal.feedback_terminal_claim", ct));
        Assert.Equal(0L, await Scalar(op, "SELECT count(*) FROM portal.feedback_revocation", ct));
        await cases.RevokeFeedback(scope, invitation, Guid.NewGuid(), ct);
        await Clean(Session(db), ct);
    }

    internal static async Task Operations(string connection, CancellationToken ct)
    {
        await using var op = new NpgsqlConnection(connection);
        await using var migration = await Migrate(op, null, ct);
        await using var db = await Runtime(connection, ct);
        var access = new Access();
        var process = new FeedbackLinkProcess(TimeProvider.System);
        var cases = access.Service(db, process);
        for (var n = 1; n <= 10; n++) await Seed(op, n, ct);

        for (var n = 1; n <= 5; n++)
        {
            var scope = Scope(n);
            var request = Id(12, n);
            var digest = Digest(n);
            await cases.IssueFeedback(scope, Id(11, n), digest, null, ct);
            var id = await Head(op, n, ct);
            await Refuse(CustomerError.Conflict, () => cases.IssueFeedback(scope, Guid.NewGuid(), Digest(100 + n), null, ct));
            await Refuse(CustomerError.Conflict, () => cases.IssueFeedback(scope, Guid.NewGuid(), Digest(100 + n), id, ct));
            Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(Digest(200 + n), request, Disposition.Stars, n, ct));
            Assert.Equal(FeedbackDecision.Applied, await cases.RedeemFeedback(digest, request, Disposition.Stars, n, ct));
            Assert.Equal(FeedbackDecision.Repeat, await cases.RedeemFeedback(digest, request, Disposition.Stars, n, ct));
            Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(digest, request, Disposition.Skip, null, ct));
            Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(digest, request, Disposition.Stars, n % 5 + 1, ct));
            Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(digest, Guid.NewGuid(), Disposition.Stars, n, ct));
            await Refuse(CustomerError.Conflict, () => cases.IssueFeedback(scope, Guid.NewGuid(), Digest(100 + n), id, ct));
            await Refuse(CustomerError.Conflict, () => cases.RevokeFeedback(scope, id, request, ct));
            Assert.Equal(FeedbackDecision.Repeat, await cases.RedeemFeedback(digest, request, Disposition.Stars, n, ct));
            await cases.RevokeFeedback(scope, id, Guid.NewGuid(), ct);
            Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(digest, request, Disposition.Stars, n, ct));
            await Refuse(CustomerError.Conflict, () => cases.RevokeFeedback(scope, id, Guid.NewGuid(), ct));
            await Clean(Session(db), ct);
        }
        Assert.Equal(5L, await Scalar(op, """
            SELECT count(*) FROM portal.case_rating r
            JOIN portal.feedback_receipt c USING (tenant_id,grant_id)
            JOIN portal.feedback_revocation v USING (tenant_id,grant_id,invitation_id)
            WHERE r.score=c.score AND r.feedback_link_score=r.score
              AND r.feedback_origin='feedback-link' AND r.feedback_link_origin=c.rating_origin
              AND r.submitted_at=c.recorded_at AND r.comment IS NULL AND v.claim_kind='stars'
            """, ct));
        var results = await cases.Results(Tenant, Customer, null, ct);
        Assert.Equal(5, results.Count);
        Assert.Equal(15, results.Stars);
        Assert.All(results.Items, item => Assert.Null(item.Comment));

        var skip = Scope(6);
        await cases.IssueFeedback(skip, Id(11, 6), Digest(6), null, ct);
        var skipped = await Head(op, 6, ct);
        foreach (var score in new int?[] { null, 0, 6 })
            Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(Digest(6), Id(12, 6), Disposition.Stars, score, ct));
        Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(Digest(6), Guid.Empty, Disposition.Skip, null, ct));
        Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(Digest(6), Id(12, 6), Disposition.Skip, 2, ct));
        Assert.Equal(FeedbackDecision.Applied, await cases.RedeemFeedback(Digest(6), Id(12, 6), Disposition.Skip, null, ct));
        Assert.Equal(FeedbackDecision.Repeat, await cases.RedeemFeedback(Digest(6), Id(12, 6), Disposition.Skip, null, ct));
        Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(Digest(6), Id(12, 6), Disposition.Stars, 5, ct));
        await Refuse(CustomerError.Conflict, () => cases.IssueFeedback(skip, Guid.NewGuid(), Digest(106), skipped, ct));
        await cases.RevokeFeedback(skip, skipped, Guid.NewGuid(), ct);
        Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(Digest(6), Id(12, 6), Disposition.Skip, null, ct));
        Assert.Equal(1L, await Scalar(op, """
            SELECT count(*) FROM portal.feedback_receipt WHERE outcome='skip' AND score IS NULL AND rating_origin IS NULL
            """, ct));
        Assert.Equal(5L, await Scalar(op, "SELECT count(*) FROM portal.case_rating", ct));

        await cases.IssueFeedback(Scope(7), Id(11, 7), Digest(7), null, ct);
        var revoked = await Head(op, 7, ct);
        await cases.RevokeFeedback(Scope(7), revoked, Guid.NewGuid(), ct);
        Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(Digest(7), Id(12, 7), Disposition.Stars, 3, ct));

        await cases.IssueFeedback(Scope(8), Id(11, 8), Digest(8), null, ct);
        var old = await Head(op, 8, ct);
        var restarted = access.Service(db, new FeedbackLinkProcess(TimeProvider.System));
        Assert.Equal(FeedbackDecision.Denied, await restarted.RedeemFeedback(Digest(8), Id(12, 8), Disposition.Stars, 3, ct));
        await Refuse(CustomerError.Conflict, () => restarted.IssueFeedback(Scope(7), Guid.NewGuid(), Digest(107), revoked, ct));
        await Refuse(CustomerError.Conflict, () => restarted.IssueFeedback(skip, Guid.NewGuid(), Digest(106), skipped, ct));
        await Refuse(CustomerError.Conflict, () => restarted.IssueFeedback(Scope(8), Id(11, 18), Digest(8), old, ct));
        Assert.Equal(old, await Head(op, 8, ct));
        await restarted.IssueFeedback(Scope(8), Id(11, 28), Digest(108), old, ct);
        Assert.NotEqual(old, await Head(op, 8, ct));
        Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(Digest(8), Id(12, 8), Disposition.Stars, 3, ct));
        Assert.Equal(FeedbackDecision.Applied, await restarted.RedeemFeedback(Digest(108), Id(12, 8), Disposition.Stars, 3, ct));

        await cases.IssueFeedback(Scope(9), Id(11, 9), Digest(9), null, ct);
        await cases.Revoke(Tenant, Customer, Scope(9).OrderId, Scope(9).GrantId, ct);
        Assert.Equal(FeedbackDecision.Denied, await cases.RedeemFeedback(Digest(9), Id(12, 9), Disposition.Stars, 4, ct));
        await Refuse(CustomerError.NotFound, () => cases.IssueFeedback(Scope(9), Id(11, 19), Digest(109), null, ct));
        Assert.Equal(1L, await Scalar(op, "SELECT count(*) FROM portal.feedback_release_gate WHERE NOT active", ct));
        Assert.Equal(10L, await Scalar(op, "SELECT count(*) FROM portal.feedback_invitation", ct));

        access.SessionUser = Recipient;
        await cases.Rate(Tenant, skip.GrantId, new(4, "  synthetic  "), ct);
        await cases.Rate(Tenant, Scope(10).GrantId, new(3, null), ct);
        await Refuse(CustomerError.Conflict, () => cases.Rate(Tenant, Scope(1).GrantId, new(1, null), ct));
        await Refuse(CustomerError.NotFound, () => cases.Rate(Tenant, Scope(9).GrantId, new(2, null), ct));
        Assert.Equal(2L, await Scalar(op, """
            SELECT count(*) FROM portal.case_rating WHERE feedback_origin='account-session'
              AND feedback_link_origin IS NULL AND feedback_link_score IS NULL
            """, ct));
        access.SessionUser = Actor;
        await Refuse(CustomerError.Conflict, () => cases.IssueFeedback(Scope(10), Id(11, 10), Digest(10), null, ct));
        await Clean(Session(db), ct);
    }
}
