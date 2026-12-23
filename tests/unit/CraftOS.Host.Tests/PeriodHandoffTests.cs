using System.Globalization;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PeriodHandoffTests
{
    private static readonly DateTime Submitted = new(2027, 2, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly PeriodRange January = PeriodRange.Closed("2027-01", Submitted);
    private static readonly DateTimeOffset Start = new(2027, 1, 20, 8, 0, 0, TimeSpan.Zero);
    private readonly TimesheetKey key = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private readonly Guid project = Guid.NewGuid();

    private Allocation Allocate(long start, long end, bool billable) =>
        new(key.TenantId, key.CompanyId, key.EmployeeId, Guid.NewGuid(), key.Id, Guid.NewGuid(), start, end, billable,
            Guid.NewGuid(), project, 7, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Submitted.AddHours(-1));

    private Allocation[] Assignments() =>
        [Allocate(Start.UtcTicks, Start.AddMinutes(45).UtcTicks, true),
         Allocate(Start.AddMinutes(45).UtcTicks, Start.AddMinutes(75).UtcTicks, false)];

    private PeriodShift Clip(params Allocation[] rows)
    {
        var shift = new RecordedShift(key, Start, Start.AddMinutes(155),
            [new(TimeKind.Work, Start, Start.AddMinutes(120)),
             new(TimeKind.Travel, Start.AddMinutes(120), Start.AddMinutes(135)),
             new(TimeKind.Break, Start.AddMinutes(140), Start.AddMinutes(155))]);
        return PeriodRules.Clip(January, new(shift, shift, 0),
            rows.Select(a => new PeriodAllocation(a.Id, a.StartUtcTicks, a.EndUtcTicks)));
    }

    private PeriodRelease Approved(PeriodShift[] shifts, long version = 1, Guid? previous = null)
    {
        var snapshot = PeriodRules.Snapshot(shifts);
        var id = Guid.NewGuid();
        var submission = new PeriodSubmission(key.TenantId, key.CompanyId, key.EmployeeId, id, Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Submitted, January.Month, January.Start, January.End,
            version, previous, "synthetic", snapshot.SourceKey, JsonSerializer.Serialize(snapshot.Report));
        return new(submission, new(key.TenantId, key.CompanyId, id, snapshot.Sources),
            new(key.TenantId, key.CompanyId, id, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), Submitted.AddMinutes(1), true));
    }

    private static PeriodScope Scope(PeriodRelease release, PeriodRecipient recipient)
    {
        var p = release.Submission;
        return new(recipient, p.TenantId, p.CompanyId, p.EmployeeId, new(p.Id, p.Month, p.Version, p.PreviousId), p.SourceKey);
    }

    private enum Result { Accepted, Replay, Conflict, Unavailable }

    // One isolated receiver per audience and person. Never accumulate different versions.
    private sealed class Inbox<T>(Func<T, PeriodReference> reference) where T : class
    {
        internal readonly Dictionary<Guid, T> Versions = [];

        internal Result Receive(T message, bool offline = false)
        {
            if (offline) return Result.Unavailable;
            var id = reference(message);
            if (Versions.TryGetValue(id.Id, out var old))
                return JsonElement.DeepEquals(JsonSerializer.SerializeToElement(old), JsonSerializer.SerializeToElement(message))
                    ? Result.Replay : Result.Conflict;

            var latest = Versions.Values.Select(reference).Where(r => r.Month == id.Month).MaxBy(r => r.Version);
            if (id.PreviousId != latest?.Id || id.Version <= (latest?.Version ?? 0)) return Result.Conflict;
            Versions.Add(id.Id, message);
            return Result.Accepted;
        }
    }

    [Fact]
    public void TwoRecipientsReconcileOneApprovedVersionWithoutAddingWorkTwice()
    {
        var rows = Assignments();
        var release = Approved([Clip(rows)]);
        PayrollBasis Pay() => PeriodHandoff.Payroll(release, Scope(release, PeriodRecipient.Payroll));
        ProjectBasis Projects() => PeriodHandoff.Projects(release, Scope(release, PeriodRecipient.Projects),
            rows.ToDictionary(a => a.Id), new HashSet<Guid> { project });
        var payroll = new Inbox<PayrollBasis>(x => x.Reference);
        var projects = new Inbox<ProjectBasis>(x => x.Reference);

        Assert.Equal(Result.Accepted, payroll.Receive(Pay()));
        Assert.Equal(Result.Unavailable, projects.Receive(Projects(), offline: true));
        Assert.Empty(projects.Versions);
        Assert.Equal(Result.Replay, payroll.Receive(Pay()));
        Assert.Equal(Result.Accepted, projects.Receive(Projects()));
        Assert.Equal(Result.Replay, projects.Receive(Projects()));

        var actual = Assert.Single(payroll.Versions.Values);
        var assigned = Assert.Single(projects.Versions.Values);
        Assert.Equal(actual.Reference, assigned.Reference);
        Assert.Equal(release.Submission.Id, actual.Reference.Id);
        const long minute = TimeSpan.TicksPerMinute;
        Assert.Equal(120 * minute, long.Parse(actual.TotalsTicks.Work, CultureInfo.InvariantCulture));
        Assert.Equal(15 * minute, long.Parse(actual.TotalsTicks.Travel, CultureInfo.InvariantCulture));
        Assert.Equal(15 * minute, long.Parse(actual.TotalsTicks.Break, CultureInfo.InvariantCulture));
        Assert.Equal(5 * minute, long.Parse(actual.TotalsTicks.Gaps, CultureInfo.InvariantCulture));
        Assert.Equal(75 * minute, assigned.Entries.Sum(x => x.Ticks));
        Assert.Equal(45 * minute, assigned.Entries.Where(x => x.Billable).Sum(x => x.Ticks));
        Assert.Equal(rows.Select(x => x.TaskId), assigned.Entries.Select(x => x.TaskId));
        Assert.Equal(rows.Select(x => x.Id), assigned.Entries.Select(x => x.AllocationId));
        Assert.All(assigned.Entries, x => Assert.Equal((project, 7L), (x.ProjectId, x.ProjectRevision)));
        Assert.Equal(Result.Conflict, projects.Receive(assigned with { Entries = [] }));
        Assert.Equal(2, Assert.Single(projects.Versions.Values).Entries.Count);
    }

    [Fact]
    public void PayloadsExposeOnlyTheFieldsForThatRecipient()
    {
        var rows = Assignments();
        var release = Approved([Clip(rows)]);
        var pay = PeriodHandoff.Payroll(release, Scope(release, PeriodRecipient.Payroll));
        var projects = PeriodHandoff.Projects(release, Scope(release, PeriodRecipient.Projects),
            rows.ToDictionary(a => a.Id), new HashSet<Guid> { project });
        static string[] Fields(object data) =>
            JsonSerializer.SerializeToElement(data).EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(["Id", "Month", "PreviousId", "Version"], Fields(pay.Reference));
        Assert.Equal(["Reference", "TotalsTicks"], Fields(pay));
        Assert.Equal(["Break", "Gaps", "Travel", "Work"], Fields(pay.TotalsTicks));
        Assert.Equal(["Entries", "Reference"], Fields(projects));
        Assert.Equal(["AllocationId", "Billable", "ProjectId", "ProjectRevision", "TaskId", "Ticks"],
            Fields(projects.Entries[0]));
    }

    [Fact]
    public void ANewApprovalCanSkipRejectedVersionsAndReplaceAllTimeWithoutRewritingHistory()
    {
        var first = Approved([Clip()]);
        var next = Approved([], 3, first.Submission.Id);
        var inbox = new Inbox<PayrollBasis>(x => x.Reference);
        static PayrollBasis Pay(PeriodRelease current) =>
            PeriodHandoff.Payroll(current, Scope(current, PeriodRecipient.Payroll));

        Assert.Equal(Result.Conflict, inbox.Receive(Pay(next)));
        Assert.Equal(Result.Accepted, inbox.Receive(Pay(first)));
        Assert.Equal(Result.Accepted, inbox.Receive(Pay(next)));
        Assert.Equal(Result.Replay, inbox.Receive(Pay(first)));
        Assert.Equal(2, inbox.Versions.Count);
        Assert.Equal("0", inbox.Versions[next.Submission.Id].TotalsTicks.Work);
        Assert.Equal(Pay(first), inbox.Versions[first.Submission.Id]);
        Assert.Throws<ModuleException>(() => PeriodHandoff.Payroll(next, Scope(first, PeriodRecipient.Payroll)));
    }

    [Fact]
    public void MissingApprovalWithdrawalStalenessAndInconsistentHistoryStopBothProjections()
    {
        var release = Approved([Clip()]);
        var p = release.Submission;
        var d = Assert.IsType<PeriodDecision>(release.Decision);
        foreach (var invalid in new[]
        {
            release with { Decision = null },
            release with { Decision = d with { Approved = false } },
            release with { Withdrawal = new(p.TenantId, p.CompanyId, p.Id, p.ActorId, Guid.NewGuid(), Submitted) },
            release with { Conflict = new(p.TenantId, p.CompanyId, p.Id) },
            release with { Decision = d with { PeriodId = Guid.NewGuid() } },
            release with { Decision = d with { ReviewerId = p.EmployeeId } },
            release with { Source = release.Source with { PeriodId = Guid.NewGuid() } },
            release with { Source = release.Source with { Sources = "[]" } },
            release with { Source = release.Source with { Sources = "{" } },
            release with { Submission = p with { Report = "{}" } },
            release with { Submission = p with { EndUtcTicks = p.EndUtcTicks - 1 } },
            release with { Submission = p with { Version = 2 } }
        })
        {
            Assert.Throws<ModuleException>(() => PeriodHandoff.Payroll(invalid, Scope(release, PeriodRecipient.Payroll)));
            Assert.Throws<ModuleException>(() => PeriodHandoff.Projects(invalid, Scope(release, PeriodRecipient.Projects),
                new Dictionary<Guid, Allocation>(), new HashSet<Guid>()));
        }
    }

    [Fact]
    public void AGrantAppliesOnlyToItsRecipientAndExactPersonalScope()
    {
        var release = Approved([Clip()]);
        var allowed = Scope(release, PeriodRecipient.Payroll);
        foreach (var wrong in new[]
        {
            allowed with { Tenant = Guid.NewGuid() }, allowed with { Company = Guid.NewGuid() },
            allowed with { Employee = Guid.NewGuid() }, allowed with { Reference = allowed.Reference with { Month = "2027-02" } },
            allowed with { Reference = allowed.Reference with { Id = Guid.NewGuid() } },
            allowed with { Reference = allowed.Reference with { Version = 2 } },
            allowed with { Reference = allowed.Reference with { PreviousId = Guid.NewGuid() } },
            allowed with { SourceKey = "" }, allowed with { Recipient = PeriodRecipient.Projects }
        })
            Assert.Equal(Failure.Forbidden, Assert.Throws<ModuleException>(() =>
                PeriodHandoff.Payroll(release, wrong)).Failure);
        Assert.Throws<ModuleException>(() => PeriodHandoff.Projects(release, allowed,
            new Dictionary<Guid, Allocation>(), new HashSet<Guid>()));
    }

    [Fact]
    public void EveryFrozenAssignmentMustResolveExactlyOrTheWholeProjectProjectionFails()
    {
        var rows = Assignments();
        var release = Approved([Clip(rows)]);
        var scope = Scope(release, PeriodRecipient.Projects);
        var lookup = rows.ToDictionary(x => x.Id);
        ProjectBasis Read() => PeriodHandoff.Projects(release, scope, lookup, new HashSet<Guid> { project });
        Assert.Throws<ModuleException>(() => PeriodHandoff.Projects(release, scope, lookup, new HashSet<Guid>()));
        var row = rows[1];
        lookup.Remove(row.Id);
        Assert.Throws<ModuleException>(Read);
        foreach (var mismatch in new[]
        {
            row with { Id = Guid.NewGuid() }, row with { TimesheetId = Guid.NewGuid() },
            row with { TenantId = Guid.NewGuid() }, row with { CompanyId = Guid.NewGuid() },
            row with { EmployeeId = Guid.NewGuid() }, row with { EndUtcTicks = row.EndUtcTicks + 1 }
        })
        {
            lookup[row.Id] = mismatch;
            Assert.Throws<ModuleException>(Read);
        }
    }

    [Fact]
    public void OverlapTravelAndChangedSourcesCannotBeCountedAsApprovedWork()
    {
        var shift = Clip(Assignments());
        var first = shift.Allocations[0];
        var second = shift.Allocations[1];
        foreach (var invalid in new[]
        {
            second with { Start = first.End - 1 },
            second with { End = Start.AddMinutes(120).UtcTicks + 1 },
            second with { Id = first.Id }
        })
        {
            var inconsistent = Approved([shift with { Allocations = [first, invalid] }]);
            Assert.Throws<ModuleException>(() =>
                PeriodHandoff.Payroll(inconsistent, Scope(inconsistent, PeriodRecipient.Payroll)));
        }

        var approved = Approved([shift]);
        var changed = approved with { Source = approved.Source with { Sources = Approved([Clip()]).Source.Sources } };
        Assert.Throws<ModuleException>(() => PeriodHandoff.Payroll(changed, Scope(approved, PeriodRecipient.Payroll)));
    }

    [Fact]
    public void ExactTicksAreSummedBeforeAnyIllustrativeHoursRounding()
    {
        var rows = Enumerable.Range(0, 3).Select(i =>
            Allocate(Start.AddSeconds(i).UtcTicks, Start.AddSeconds(i + 1).UtcTicks, true)).ToArray();
        var release = Approved([Clip(rows)]);
        var lines = PeriodHandoff.Projects(release, Scope(release, PeriodRecipient.Projects),
            rows.ToDictionary(x => x.Id), new HashSet<Guid> { project }).Entries;
        static decimal Hours(long ticks) => decimal.Round((decimal)ticks / TimeSpan.TicksPerHour, 6, MidpointRounding.ToEven);
        Assert.Equal(3 * TimeSpan.TicksPerSecond, lines.Sum(x => x.Ticks));
        Assert.Equal(0.000834m, lines.Sum(x => Hours(x.Ticks)));
        Assert.Equal(0.000833m, Hours(lines.Sum(x => x.Ticks)));
    }

    [Fact]
    public void OnlyOneTickOfACrossMonthAssignmentBelongsToJanuary()
    {
        var end = new DateTimeOffset(January.End, TimeSpan.Zero);
        var shift = new RecordedShift(key, end.AddMinutes(-1), end.AddMinutes(1),
            [new(TimeKind.Work, end.AddMinutes(-1), end.AddMinutes(1))]);
        var row = Allocate(January.End - 1, January.End + 1, false);
        var clipped = PeriodRules.Clip(January, new(shift, shift, 0),
            [new(row.Id, row.StartUtcTicks, row.EndUtcTicks)]);
        var release = Approved([clipped]);
        var result = PeriodHandoff.Projects(release, Scope(release, PeriodRecipient.Projects),
            new Dictionary<Guid, Allocation> { [row.Id] = row }, new HashSet<Guid> { project });
        Assert.Equal(1L, Assert.Single(result.Entries).Ticks);
    }
}
