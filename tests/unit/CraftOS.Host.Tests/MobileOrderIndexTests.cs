using System.Text.Json;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Scheduling;
using CraftOS.Scheduling.Contracts.V1;
using Xunit;
using static CraftOS.Scheduling.MobileOrders;

namespace CraftOS.Host.Tests;

public sealed class MobileOrderIndexTests
{
    private static readonly string[] Rights = ["crm.customers.read", "crm.properties.read", "projects.directory.read",
        "projects.orders.read", "scheduling.mobile.read", "scheduling.personal.read"];
    private readonly Guid tenant = Guid.NewGuid(), company = Guid.NewGuid(), account = Guid.NewGuid();
    private readonly MobileWorker worker = new(Guid.NewGuid(), 5, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2031, 2, 3, 10, 0, 0, TimeSpan.Zero);

    private OrderIndex Open(MobileWorker? workerOverride = null, string[]? rights = null, bool session = true,
        Guid? companyOverride = null, Guid? tenantOverride = null, DateTimeOffset? now = null) =>
        new(tenantOverride ?? tenant, companyOverride ?? company,
            new(tenant, account, worker.MembershipId, false, (rights ?? Rights).ToHashSet(), [new(company, "Betrieb")]),
            session, workerOverride ?? worker, now ?? Now);

    private IndexCandidate Create(int number = 1, bool team = false)
    {
        var id = new Guid(number, 0, 0, new byte[8]);
        var lead = team ? Guid.NewGuid() : worker.EmployeeId;
        var appointment = Guid.NewGuid();
        var plan = new AppointmentPlan("Keine Ausgabe", DateOnly.FromDateTime(Now.UtcDateTime), "09:00", "UTC",
            120, worker.BranchId, lead, false, "confirmed", null);
        var current = new Appointment(tenant, company, appointment, 3, Guid.NewGuid(), 1, 1, 1, plan.Day, lead, null,
            Now.AddHours(-1).UtcDateTime, Now.AddHours(1).UtcDateTime, false, JsonSerializer.Serialize(plan),
            Guid.NewGuid(), Now.AddDays(-1).UtcDateTime);
        var task = new ReleasedTask(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), $"A-{number}", Guid.NewGuid(), !team);
        var release = new MobileTaskRelease(tenant, company, account, worker.MembershipId, Guid.NewGuid(), Guid.NewGuid(),
            10 + number, task);
        var link = new MobileOrderLink(3, team ? worker.TeamId : null, account, release.Customer, release.Project,
            release.Revision, task.TaskId, task.PackageId, task.OrderId, task.SiteId);
        var grant = new IndexGrant(tenant, company, worker.BranchId, worker.EmployeeId, worker.Revision,
            worker.MembershipId, appointment, id, 2, 2, false, link);
        var content = new { Requirements = new WorkResources(link.TeamId, null, null, []), Owners = new { } };
        var allocation = new Allocation(tenant, company, appointment, 3, team ? [lead, worker.EmployeeId] : [lead],
            JsonSerializer.Serialize(content), current.ActorId, current.OccurredAt);
        return new(grant, current, allocation, release, []);
    }

    private static void Fails(Failure expected, Action run) =>
        Assert.Equal(expected, Assert.Throws<ModuleException>(run).Failure);

    private static void Hidden(OrderIndex index, IndexCandidate row)
    {
        Assert.Empty(index.List([row]).Items);
        Fails(Failure.NotFound, () => index.Detail(row.Grant.Id, row));
        Fails(Failure.NotFound, () => index.Capture(row.Grant.Id, row));
        Fails(Failure.NotFound, () => index.List([row], row.Grant.Id));
    }

    [Fact]
    public void NoSessionOrMissingSingleRightFailsBeforeListing()
    {
        foreach (var right in Rights) Fails(Failure.Forbidden, () => Open(rights: Rights.Except([right]).ToArray()));
        Fails(Failure.Forbidden, () => Open(session: false));
        Fails(Failure.Forbidden, () => Open(companyOverride: Guid.NewGuid()));
        Fails(Failure.Forbidden, () => Open(tenantOverride: Guid.NewGuid()));
        Fails(Failure.Forbidden, () => Open(worker with { MembershipId = Guid.NewGuid() }));
        Fails(Failure.Forbidden, () => Open(worker with { BranchId = Guid.Empty }));
    }

    [Fact]
    public void TwoProjectsUseTheirOwnRevisionsAndOnlyTheMinimalFields()
    {
        var index = Open();
        var a = Create();
        var b = Create(2, team: true);
        var other = Create(3);
        var page = index.List([a, b, other with { Release = null }]);
        Assert.Equal(new[] { "A-1", "A-2" }, page.Items.Select(x => x.OrderNumber));
        Assert.Null(page.Next);
        var detail = index.Detail(b.Grant.Id, b);
        Assert.Equal(12, detail.ProjectRevision);
        Assert.Equal(b.Grant.Link.SiteId, detail.Assignment.SiteId);
        Assert.Equal(b.Grant.Link.OrderId, detail.Assignment.OrderId);
        Assert.Equal(11, index.Detail(a.Grant.Id, a).ProjectRevision);
        static void Fields(object value, params string[] names) =>
            Assert.Equal(names.Order(), JsonSerializer.SerializeToElement(value, JsonSerializerOptions.Web)
                .EnumerateObject().Select(p => p.Name).Order());
        Fields(page, "items", "next");
        Fields(page.Items[0], "assignmentId", "assignmentRevision", "orderNumber");
        Fields(detail, "projectRevision", "assignment");
        Fields(detail.Assignment, "assignmentId", "assignmentRevision", "allocationRevision",
            "taskId", "packageId", "orderId", "orderNumber", "siteId");
    }

    [Fact]
    public void LabelsAreAnExactSeparateWireProjectionAndNeverAlterV1Detail()
    {
        var index = Open();
        var row = Create();
        var capture = index.Capture(row.Grant.Id, row);
        var labels = new MobileSiteLabels(capture.CustomerId, capture.SiteId, "Kunde Ä\uD83D\uDE00", 4, "Objekt Süd", 7);
        var detail = OrderIndex.PublicLabels(capture, labels);
        Assert.Equal(1, detail.SchemaVersion);
        Assert.Equal(capture.ProjectRevision, detail.ProjectRevision);
        Assert.Equal(index.Detail(row.Grant.Id, row).Assignment, detail.Assignment);
        Assert.Equal(new MobileOrderLabel(labels.CustomerName, 4), detail.Customer);
        Assert.Equal(new MobileOrderLabel(labels.SiteName, 7), detail.Site);
        static void Fields(object value, params string[] names) =>
            Assert.Equal(names.Order(), JsonSerializer.SerializeToElement(value, JsonSerializerOptions.Web)
                .EnumerateObject().Select(p => p.Name).Order());
        Fields(detail, "schemaVersion", "projectRevision", "assignment", "customer", "site");
        Fields(detail.Customer, "name", "revision");
        Fields(detail.Site, "name", "revision");
        Fields(detail.Assignment, "assignmentId", "assignmentRevision", "allocationRevision",
            "taskId", "packageId", "orderId", "orderNumber", "siteId");
        Fields(index.Detail(row.Grant.Id, row), "projectRevision", "assignment");
    }

    [Theory]
    [InlineData("1999-12-31T23:00:00Z", "2000-01-01T00:00:00+01:00")]
    [InlineData("2031-02-03T07:00:00Z", "2031-02-03T08:00:00+01:00")]
    [InlineData("2031-05-04T22:05:00Z", "2031-05-05T00:05:00+02:00")]
    [InlineData("2031-03-30T00:59:00Z", "2031-03-30T01:59:00+01:00")]
    [InlineData("2031-03-30T01:00:00Z", "2031-03-30T03:00:00+02:00")]
    [InlineData("2031-10-26T00:30:00Z", "2031-10-26T02:30:00+02:00")]
    [InlineData("2031-10-26T01:30:00Z", "2031-10-26T02:30:00+01:00")]
    [InlineData("2199-12-31T22:59:00Z", "2199-12-31T23:59:00+01:00")]
    public void VisitUsesOnlyTheBoundInstantAndAddsOnlyItsBerlinStart(string instant, string expected)
    {
        var row = Create(team: true);
        var utc = DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture).UtcDateTime;
        var capture = Open().Capture(row.Grant.Id, row) with { BookingStartUtc = utc, BookingEndUtc = utc.AddHours(1) };
        var labels = new MobileSiteLabels(capture.CustomerId, capture.SiteId, "Kunde", 4, "Objekt", 7);
        var v1 = OrderIndex.PublicLabels(capture, labels);
        var visit = OrderIndex.PublicVisit(capture, labels);
        Assert.Equal(new MobileOrderVisitDetail(2, v1.ProjectRevision, v1.Assignment, v1.Customer, v1.Site, expected), visit);
        var json = JsonSerializer.SerializeToElement(visit, JsonSerializerOptions.Web);
        Assert.Equal(new[] { "assignment", "customer", "projectRevision", "schemaVersion", "site", "visitStart" },
            json.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(utc, json.GetProperty("visitStart").GetDateTimeOffset().UtcDateTime);
    }

    [Fact]
    public void VisitNeverRoundsOrGuessesUtcAndRejectsBerlinOutsidePlanningYears()
    {
        var row = Create();
        var capture = Open().Capture(row.Grant.Id, row);
        var labels = new MobileSiteLabels(capture.CustomerId, capture.SiteId, "Kunde", 4, "Objekt", 7);
        var start = capture.BookingStartUtc;
        foreach (var invalid in new[]
        {
            DateTime.SpecifyKind(start, DateTimeKind.Local), DateTime.SpecifyKind(start, DateTimeKind.Unspecified),
            start.AddTicks(1), start.AddSeconds(1), start.AddTicks(-1),
            new DateTime(1999, 12, 31, 22, 59, 0, DateTimeKind.Utc),
            new DateTime(2199, 12, 31, 23, 0, 0, DateTimeKind.Utc)
        })
            Fails(Failure.NotFound, () => OrderIndex.PublicVisit(capture with { BookingStartUtc = invalid }, labels));
        Fails(Failure.NotFound, () => OrderIndex.PublicVisit(capture, null));
        Fails(Failure.NotFound, () => OrderIndex.PublicVisit(capture, labels with { SiteId = Guid.NewGuid() }));
        Fails(Failure.NotFound, () => OrderIndex.PublicVisit(capture, labels with { CustomerRevision = 0 }));
    }

    [Fact]
    public void LabelsFailClosedForMismatchedOrInvalidProjection()
    {
        var index = Open();
        var row = Create();
        var capture = index.Capture(row.Grant.Id, row);
        var labels = new MobileSiteLabels(capture.CustomerId, capture.SiteId, "Kunde", 1, "Objekt", 1);
        Fails(Failure.NotFound, () => OrderIndex.PublicLabels(capture, null));
        foreach (var invalid in new[]
        {
            labels with { CustomerId = Guid.NewGuid() }, labels with { SiteId = Guid.NewGuid() },
            labels with { CustomerRevision = 0 }, labels with { SiteRevision = -1 }
        })
            Fails(Failure.NotFound, () => OrderIndex.PublicLabels(capture, invalid));
        foreach (var name in new[] { "", "  ", "Kunde\u0000", "Objekt\u0085", "\uD800", "\uDC00", new string('x', 161) })
        {
            Fails(Failure.NotFound, () => OrderIndex.PublicLabels(capture, labels with { CustomerName = name }));
            Fails(Failure.NotFound, () => OrderIndex.PublicLabels(capture, labels with { SiteName = name }));
        }
        var max = new string('x', 158) + "\uD83D\uDE00";
        Assert.Equal(max, OrderIndex.PublicLabels(capture, labels with { SiteName = max }).Site.Name);
        Assert.Equal(" Name ", OrderIndex.PublicLabels(capture, labels with { CustomerName = " Name " }).Customer.Name);
    }

    [Fact]
    public void ExactCaptureIncludesEveryPinnedScopeNotAReconstructedPublicDetail()
    {
        var index = Open();
        foreach (var row in new[] { Create(), Create(2, team: true) })
        {
            var g = row.Grant; var link = g.Link;
            var capture = index.Capture(g.Id, row);
            Assert.Equal(new OwnMobileOrderCapture(tenant, company, account, worker.MembershipId,
                worker.BranchId, worker.EmployeeId, worker.Revision, g.Appointment, link.AllocationRevision,
                link.TeamId, g.Id, g.Revision, link.CustomerId, link.ProjectId, link.ProjectRevision,
                link.TaskId, link.PackageId, link.OrderId, row.Release!.Task.OrderNumber, link.SiteId,
                row.Current.StartUtc, row.Current.EndUtc, Now.UtcDateTime), capture);
            Assert.Equal(index.Detail(g.Id, row), OrderIndex.PublicDetail(capture));
        }
        var a = Create(); var b = Create(2);
        Fails(Failure.NotFound, () => index.Capture(a.Grant.Id, b));
        Fails(Failure.NotFound, () => index.Capture(a.Grant.Id, null));
        Hidden(index, a with { Current = a.Current with { EndUtc = DateTime.SpecifyKind(a.Current.EndUtc, DateTimeKind.Unspecified) } });
    }

    private sealed class CaptureClock(DateTimeOffset now) : TimeProvider
    {
        internal DateTimeOffset Current { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Current;
    }

    [Fact]
    public async Task CaptureCallbackCannotEscapeKnownExpiryOrRevocationDuringAnAwait()
    {
        var index = Open(); var row = Create();
        foreach (var mode in new[] { "valid", "end", "clock-rollback", "session-revoked", "cancelled" })
        {
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var clock = new CaptureClock(Now.AddTicks(1));
            using var cancel = new CancellationTokenSource();
            var callbacks = 0; var checks = 0;
            var result = index.WithCapture(row.Grant.Id, row, async (capture, token) =>
            {
                Assert.Equal(cancel.Token, token);
                Assert.Equal(index.Capture(row.Grant.Id, row), capture);
                callbacks++;
                entered.TrySetResult();
                await release.Task;
                return OrderIndex.PublicDetail(capture);
            }, _ =>
            {
                checks++;
                return mode == "session-revoked" ? Task.FromException(ModuleException.Forbidden()) : Task.CompletedTask;
            }, clock, cancel.Token);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.False(result.IsCompleted);
            if (mode == "end") clock.Current = Now.AddHours(1);
            if (mode == "clock-rollback") clock.Current = Now;
            if (mode == "cancelled") cancel.Cancel();
            release.TrySetResult();
            if (mode == "valid") Assert.Equal(index.Detail(row.Grant.Id, row), await result);
            else if (mode == "cancelled") await Assert.ThrowsAnyAsync<OperationCanceledException>(() => result);
            else Assert.Equal(mode == "session-revoked" ? Failure.Forbidden : Failure.NotFound,
                (await Assert.ThrowsAsync<ModuleException>(() => result)).Failure);
            Assert.Equal(1, callbacks);
            Assert.Equal(mode == "cancelled" ? 0 : 1, checks);
        }
    }

    [Fact]
    public async Task CaptureNeverInvokesCallbackForHiddenOrAlreadyExpiredAssignment()
    {
        var index = Open(); var row = Create(); var callbacks = 0;
        Task<int> Read(OwnMobileOrderCapture _, CancellationToken token) { callbacks++; return Task.FromResult(1); }
        foreach (var candidate in new[] { row with { Grant = row.Grant with { Withdrawn = true } },
            row with { Grant = row.Grant with { Branch = Guid.NewGuid() } }, row with { Release = null }, row })
        {
            var clock = new CaptureClock(candidate == row ? Now.AddHours(1) : Now);
            Assert.Equal(Failure.NotFound, (await Assert.ThrowsAsync<ModuleException>(() => index.WithCapture(
                row.Grant.Id, candidate, Read, _ => Task.CompletedTask, clock, CancellationToken.None))).Failure);
        }
        Assert.Equal(0, callbacks);
    }

    [Fact]
    public void ATransferOrForeignAssignmentCannotBeReadOrUsedAsCursor()
    {
        var row = Create();
        var g = row.Grant;
        var foreign = Guid.NewGuid();
        foreach (var changed in new[]
        {
            g with { Tenant = foreign }, g with { Company = foreign }, g with { Branch = foreign },
            g with { Employee = foreign }, g with { EmployeeRevision = 4 }, g with { Membership = foreign },
            g with { Link = g.Link with { UserId = foreign } }, g with { Appointment = foreign },
            g with { Withdrawn = true }, g with { LatestRevision = 3 }
        }) Hidden(Open(), row with { Grant = changed });
        Hidden(Open(worker with { Revision = worker.Revision + 2 }), row);
        Hidden(Open(worker with { BranchId = foreign }), row);
    }

    [Fact]
    public void AnOldSiteOrAnotherProjectReleaseCannotSubstituteForTheCurrentTask()
    {
        var row = Create();
        var release = row.Release!;
        var other = Guid.NewGuid();
        var task = release.Task;
        foreach (var changed in new[]
        {
            release with { Tenant = other }, release with { Company = other }, release with { Customer = other },
            release with { Project = other }, release with { User = other }, release with { Membership = other },
            release with { Revision = release.Revision + 1 }, release with { Task = task with { Direct = false } },
            release with { Task = task with { TaskId = other } }, release with { Task = task with { SiteId = other } },
            release with { Task = task with { OrderId = other } }, release with { Task = task with { PackageId = other } }
        }) Hidden(Open(), row with { Release = changed });
        Hidden(Open(), row with { Release = null });
    }

    [Fact]
    public void OnlyTheUnchangedTeamBookingAndItsActualMembersQualify()
    {
        var row = Create(team: true);
        var b = row.Booking;
        var a = row.Current;
        Hidden(Open(worker with { TeamId = Guid.NewGuid() }), row);
        Hidden(Open(), row with { Booking = b with { Members = [b.Members[0]] } });
        Hidden(Open(), row with { Booking = b with { Revision = b.Revision + 1 } });
        Hidden(Open(), row with { Current = a with { Revision = 4 }, Booking = b with { Revision = 4 } });
        Hidden(Open(), row with { Current = a with { Cancelled = true } });
        Hidden(Open(), row with { Current = a with { PrivateMemberId = worker.MembershipId } });
        Hidden(Open(), row with { Current = a with { CompanyId = Guid.NewGuid() } });
        Hidden(Open(), row with { Current = a with { TenantId = Guid.NewGuid() } });
    }

    [Fact]
    public void OnlyAbsenceInTheRemainingWindowBlocksTheBooking()
    {
        var row = Create();
        var active = new PlanningBlock(worker.EmployeeId, Now.AddMinutes(-5), Now.AddTicks(1));
        Hidden(Open(), row with { Absences = [active] });
        Hidden(Open(now: Now.AddHours(1)), row);
        Assert.Single(Open().List([row with { Absences = [
            active with { EndUtc = Now }, active with { EmployeeId = Guid.NewGuid() },
            new(worker.EmployeeId, Now.AddHours(1), Now.AddHours(2))] }]).Items);
    }

    [Fact]
    public void PageBoundaryCountsOnlyVisibleBookingsAndRechecksTheExactCursor()
    {
        var index = Open();
        var rows = Enumerable.Range(1, 30).Select(i => Create(i)).ToArray();
        rows[2] = rows[2] with { Release = null };
        rows[26] = rows[26] with { Release = null };
        var first = index.List(rows);
        Assert.Equal(25, first.Items.Length);
        Assert.Equal(rows[25].Grant.Id, first.Next);
        var last = index.List(rows[25..], first.Next);
        Assert.Equal(new[] { "A-28", "A-29", "A-30" }, last.Items.Select(x => x.OrderNumber));
        Assert.Null(last.Next);
        Assert.Null(index.List(rows[..27]).Next);
        Assert.Empty(index.List(rows, rows[^1].Grant.Id).Items);
        Fails(Failure.NotFound, () => index.List(rows[26..], first.Next));
        rows[25] = rows[25] with { Release = null };
        Fails(Failure.NotFound, () => index.List(rows, first.Next));
    }

    [Fact]
    public void TwoBookingsForOneOrderRemainDistinctWhenOnlyOneIsWithdrawn()
    {
        var index = Open();
        var a = Create();
        var b = Create(2);
        b = b with { Grant = b.Grant with { Link = a.Grant.Link }, Release = a.Release };
        Assert.Equal(new[] { a.Grant.Id, b.Grant.Id }, index.List([a, b]).Items.Select(x => x.AssignmentId));
        var old = a with { Grant = a.Grant with { LatestRevision = 3 } };
        Assert.Equal(b.Grant.Id, Assert.Single(index.List([old, b]).Items).AssignmentId);
        Fails(Failure.NotFound, () => index.List([old, b], old.Grant.Id));
        Fails(Failure.NotFound, () => index.Detail(a.Grant.Id, b));
    }

    [Fact]
    public void HiddenRowsDoNotFillThePageOrCauseAnExtraReadAfterTheLookahead()
    {
        IEnumerable<IndexCandidate> Rows()
        {
            for (var i = 1; i <= 60; i++) yield return Create(i) with { Release = null };
            for (var i = 61; i <= 86; i++) yield return Create(i);
            throw new InvalidOperationException("Only one visible lookahead is needed.");
        }

        var page = Open().List(Rows());
        Assert.Equal(25, page.Items.Length);
        Assert.Equal("A-61", page.Items[0].OrderNumber);
        Assert.Equal("A-85", page.Items[^1].OrderNumber);
        Assert.Equal(page.Items[^1].AssignmentId, page.Next);
    }

    [Fact]
    public void TheDetailAndCursorCannotFallBackToAnUnrelatedOrEmptySelection()
    {
        var index = Open();
        var row = Create();
        Fails(Failure.NotFound, () => index.Detail(row.Grant.Id, null));
        Fails(Failure.NotFound, () => index.Detail(Guid.NewGuid(), row));
        Fails(Failure.NotFound, () => index.List([], row.Grant.Id));
        Fails(Failure.Invalid, () => index.Detail(Guid.Empty, row));
        Fails(Failure.Invalid, () => index.List([], Guid.Empty));
        Fails(Failure.Conflict, () => index.List([row, row]));
        Fails(Failure.Conflict, () => index.List([Create(2), row]));
    }
}
