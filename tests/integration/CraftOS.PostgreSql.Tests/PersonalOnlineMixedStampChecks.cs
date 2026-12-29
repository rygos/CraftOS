using CraftOS.Context;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CraftOS.PostgreSql.Tests;

internal static partial class PendingStampChecks
{
    // Test-only composition of the *existing* online plan and the actual
    // persistent journal. The identity/issuance and terminal/card evidence
    // below are explicitly synthetic. Neither the fixture nor the pure
    // plan is a runtime authority or a new device event signing contract.
    private sealed record PlannedRow(Guid Id, int Action, long Ticks, int Channel,
        Guid Source, long SourceRevision, Guid? Card, long? CardRevision);

    private sealed record PlannedCase(Guid Branch, Guid Actor, Guid Member);

    private static async Task VerifyPlannedMobileSequence(TimeTrackingDbContext db, string connectionString,
        CancellationToken ct)
    {
        var tenant = Guid.NewGuid();
        var company = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var employee = Guid.NewGuid();
        var actor = new ModuleActor(tenant, Guid.NewGuid(), Guid.NewGuid(), false,
            new HashSet<string> { "timetracking.self.read", "timetracking.self.write" },
            [new(company, "Synthetische Prüfung")]);
        var branches = new Dictionary<Guid, Guid> { [employee] = branch };
        var access = new Access(actor, employee, branches);
        var authority = new Authority();
        var own = new OwnTimesheets(db, access, access);
        var journal = new PendingStampJournal(db, own, access, authority);
        var workplace = new StampWorkplace(new(tenant, company, employee), branch);
        var mobile = new OnlineStampAuthority(workplace, actor.UserId, actor.MembershipId,
            Guid.NewGuid(), authority.Mobile, authority.SourceRevision);

        // A synthetic issuance map only: the journal persists the source
        // revision, not the personal issuing session. The real Identity
        // authority must independently prove that mapping before any
        // product adapter can use the plan on persisted history.
        var syntheticIssuance = new Dictionary<(Guid Device, long Revision), Guid>
        {
            [(mobile.DeviceId, mobile.DeviceRevision)] = mobile.SessionId
        };
        var caseId = Guid.NewGuid();

        await db.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
        try
        {
            async Task<(PlannedCase? Header, PlannedRow[] Rows, bool Closed)> ReadJournal() =>
                await own.Scope(tenant, company, true, async (person, current) =>
                {
                    Assert.Equal(employee, person);
                    Assert.Equal(actor.UserId, current.UserId);
                    Assert.Equal(actor.MembershipId, current.MembershipId);
                    Assert.Equal(branch, branches[person]);
                    await db.Database.ExecuteSqlAsync($"""
                        SELECT set_config('craftos.branch_id',{branch.ToString()},true),
                               set_config('craftos.operation','time_tracking.stamp',true)
                        """, ct);
                    var header = await db.Database.SqlQuery<PlannedCase>($"""
                        SELECT branch_id AS "Branch",actor_id AS "Actor",membership_id AS "Member"
                        FROM time_tracking.stamp_case WHERE tenant_id={tenant} AND company_id={company}
                          AND employee_id={person} AND id={caseId}
                        """).SingleOrDefaultAsync(ct);
                    var rows = await db.Database.SqlQuery<PlannedRow>($"""
                        SELECT id AS "Id", action AS "Action", utc_ticks AS "Ticks", channel AS "Channel",
                            source_id AS "Source", source_revision AS "SourceRevision",
                            card_assignment_id AS "Card", card_revision AS "CardRevision"
                        FROM time_tracking.stamp_event WHERE tenant_id={tenant} AND company_id={company}
                          AND employee_id={person} AND case_id={caseId}
                        ORDER BY utc_ticks,id
                        """).ToArrayAsync(ct);
                    var closed = await db.Database.SqlQuery<bool>($"""
                        SELECT EXISTS (SELECT 1 FROM time_tracking.stamp_resolution
                        WHERE tenant_id={tenant} AND company_id={company} AND employee_id={person}
                          AND case_id={caseId}) AS "Value"
                        """).SingleAsync(ct);
                    return (header, rows, closed);
                }, ct);

            async Task<OnlineStampCase?> LoadMobileCase()
            {
                var history = await ReadJournal();
                if (history.Header is null)
                {
                    Assert.Empty(history.Rows);
                    Assert.False(history.Closed);
                    return null;
                }
                Assert.Equal(new PlannedCase(branch, actor.UserId, actor.MembershipId), history.Header);
                var rows = history.Rows.Select(row =>
                {
                    // This test loader is intentionally mobile-only prior to
                    // the terminal end. It never omits a terminal event to
                    // make the plan accept a new mobile action afterwards.
                    Assert.Equal((int)StampChannel.Mobile, row.Channel);
                    Assert.Null(row.Card);
                    Assert.Null(row.CardRevision);
                    Assert.True(syntheticIssuance.TryGetValue((row.Source, row.SourceRevision), out var session));
                    Assert.Equal(mobile.DeviceId, row.Source);
                    Assert.Equal(mobile.DeviceRevision, row.SourceRevision);
                    return new OnlineStampEntry(caseId,
                        new(row.Id, (StampAction)row.Action, new DateTimeOffset(row.Ticks, TimeSpan.Zero),
                            StampChannel.Mobile, row.Source),
                        mobile with { SessionId = session });
                }).ToArray();
                return new OnlineStampCase(caseId, workplace, actor.UserId, actor.MembershipId,
                    history.Closed, rows);
            }

            var startAt = new DateTimeOffset(2027, 3, 1, 7, 0, 0, TimeSpan.Zero).AddTicks(7);
            var requests = new[]
            {
                new PostPersonalOnlineStamp(caseId, Guid.NewGuid(), "start", mobile.DeviceId, mobile.DeviceRevision),
                new PostPersonalOnlineStamp(caseId, Guid.NewGuid(), "pause", mobile.DeviceId, mobile.DeviceRevision),
                new PostPersonalOnlineStamp(caseId, Guid.NewGuid(), "resume", mobile.DeviceId, mobile.DeviceRevision)
            };
            var times = new[] { startAt, startAt.AddMinutes(90), startAt.AddMinutes(105) };
            for (var index = 0; index < requests.Length; index++)
            {
                var request = requests[index];
                var history = await LoadMobileCase();
                var decision = PersonalOnlineStampPlan.Decide(request, mobile, history, null, false,
                    () => times[index]);
                Assert.True(decision.Created);
                Assert.Equal(times[index].UtcTicks, decision.Entry.Event.At.UtcTicks);
                Assert.True(await journal.Admit(tenant, company, caseId, decision.Entry.Event, ct));

                // Plan replay reconstructed from real persisted journal
                // rows plus the explicit synthetic issuance map. It must
                // not consult the clock or invent another event.
                var persisted = await LoadMobileCase();
                Assert.NotNull(persisted);
                var previous = Assert.Single(persisted!.Events, item => item.Event.Id == request.EventId);
                Assert.Equal(decision.Entry, previous);
                var replay = PersonalOnlineStampPlan.Decide(request, mobile, persisted, previous, false,
                    () => throw new InvalidOperationException("Replay must not sample a new clock."));
                Assert.False(replay.Created);
                Assert.Equal(decision.Entry, replay.Entry);
                Assert.False(await journal.Admit(tenant, company, caseId, replay.Entry.Event, ct));

                authority.Revoked = true;
                await Refused(Failure.Forbidden, () => journal.Admit(tenant, company, caseId, replay.Entry.Event, ct));
                authority.Revoked = false;
                Assert.Equal(index + 1, (await ReadJournal()).Rows.Length);
            }

            var mobileHistory = await LoadMobileCase();
            Assert.NotNull(mobileHistory);
            var lastRequest = requests[^1];
            var prior = Assert.Single(mobileHistory!.Events, item => item.Event.Id == lastRequest.EventId);
            var newer = mobile with { SessionId = Guid.NewGuid(), DeviceRevision = mobile.DeviceRevision + 1 };
            Assert.Throws<InvalidOperationException>(() => PersonalOnlineStampPlan.Decide(
                lastRequest with { DeviceRevision = newer.DeviceRevision }, newer, mobileHistory, prior, false,
                () => throw new Exception("Stale replay must not sample a clock.")));
            var checksBeforeForeignCompany = authority.Checks;
            await Refused(Failure.NotFound, () => journal.Admit(tenant, Guid.NewGuid(), caseId, prior.Event, ct));
            Assert.Equal(checksBeforeForeignCompany, authority.Checks);
            branches[employee] = Guid.NewGuid();
            await Refused(Failure.NotFound, () => journal.Admit(tenant, company, caseId, prior.Event, ct));
            branches[employee] = branch;

            // The stationary adapter reads this same history under lock.
            // Only the reader, issuance and credentials are simulated here.
            var endId = Guid.NewGuid();
            using var reader = new SimulatedStampReader(new(Guid.Empty, Guid.NewGuid(), endId, caseId,
                workplace, actor.UserId, actor.MembershipId, authority.Terminal, 1, authority.Card, 1));
            var station = journal.StationaryEnds(reader, new Clock(startAt.AddMinutes(135)));
            // Simulate loss of the acknowledged result after commit. A new
            // physical connection must recover the original instant without
            // access to the old receiver or another clock sample.
            _ = await station.Receive(tenant, company, endId, reader.Tap(), ct);
            var late = new EndClock(startAt.AddHours(5));
            await using var retryDb = new TimeTrackingDbContext(TimeTrackingDbContext.Configure(connectionString));
            await retryDb.Database.OpenConnectionAsync(ct);
            await retryDb.Database.ExecuteSqlRawAsync("SET ROLE craftos_host_runtime", ct);
            var retry = new PendingStampJournal(retryDb, new OwnTimesheets(retryDb, access, access), access, authority)
                .StationaryEnds(reader, late);
            var end = await retry.Receive(tenant, company, endId, reader.Tap(), ct);
            Assert.False(end.Created);
            Assert.Equal(startAt.AddMinutes(135), end.At);
            Assert.Equal(0, late.Reads);
            var final = await ReadJournal();
            Assert.False(final.Closed);
            Assert.Equal(4, final.Rows.Length);
            Assert.Equal(requests.Select(r => r.EventId).Append(end.EventId), final.Rows.Select(row => row.Id));
            Assert.Equal(times.Select(t => t.UtcTicks).Append(end.At.UtcTicks), final.Rows.Select(row => row.Ticks));
            Assert.Equal(new[] { (int)StampChannel.Mobile, (int)StampChannel.Mobile, (int)StampChannel.Mobile,
                (int)StampChannel.StationaryNfc }, final.Rows.Select(row => row.Channel).ToArray());
            Assert.Equal(authority.Terminal, final.Rows[^1].Source);
            Assert.Equal(authority.Card, final.Rows[^1].Card);
            Assert.Equal(1L, final.Rows[^1].CardRevision);
            // The complete manifest is independently supplied by the
            // synthetic fixture, not inferred from the presence of End.
            authority.Manifest = [.. requests.Select(r => r.EventId), end.EventId];
            var resolutionId = Guid.NewGuid();
            var receipt = await journal.Reconcile(tenant, company, caseId, resolutionId, ct);
            Assert.NotNull(receipt.ShiftId);
            Assert.Equal(receipt, await journal.Reconcile(tenant, company, caseId, resolutionId, ct));
            var sheet = await own.Read(tenant, company, receipt.ShiftId!.Value, ct);
            Assert.Equal("72000000000", sheet.TotalsTicks.Work);
            Assert.Equal("9000000000", sheet.TotalsTicks.Break);
            Assert.True((await ReadJournal()).Closed);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("RESET ROLE", ct);
        }
        // Only the isolated fixture bootstrap connection checks durable
        // counts; the actual journal and its reads ran under runtime role.
        Assert.Equal(4, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM time_tracking.stamp_event WHERE tenant_id={tenant}
            """).SingleAsync(ct));
        Assert.Equal(1, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM time_tracking.stamp_case WHERE tenant_id={tenant}
            """).SingleAsync(ct));
        Assert.Equal(1, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM time_tracking.stamp_resolution WHERE tenant_id={tenant}
            """).SingleAsync(ct));
        Assert.Equal(1, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM time_tracking.timesheet WHERE tenant_id={tenant}
            """).SingleAsync(ct));
    }
}
