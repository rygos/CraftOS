using System.Collections.Immutable;
using System.Reflection;
using System.Security.Cryptography;
using CraftOS.FieldService;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class WorkReportRevisionComparisonTests
{
    private static Guid Id(int n) => Guid.Parse($"00000000-0000-4000-8000-{n:x12}");
    private static readonly WorkContext Context = new(Id(1), Id(2), Id(3), Id(4), Id(5), Id(6), Id(7),
        8, Id(9), Id(10), Id(11), Id(12));
    private static readonly ReportAssignment Assignment = new(Context, Id(13), 14, Id(15), Id(16), 17, 18, null);
    private static readonly Guid ReportId = Id(19);
    private static readonly SheetVersion Photo = new(Id(20), Id(21), 1, new string('a', 64));
    private static readonly SheetVersion OtherPhoto = new(Id(22), Id(23), 1, new string('b', 64));

    private static ReportDraft Draft(long expected = 0, ReportAssignment? owner = null) =>
        new(ReportId, expected, owner ?? Assignment, "Pumpe geprüft", "Funktion im Test",
            ["Nachprüfung ausstehend"], [], []);

    private static ReportAccess Access(ReportDraft draft, params ReportChecklistRelease[] checklists) =>
        new(draft.Assignment, true, true,
            [.. draft.Media.Select(pin => new ReportMediaRelease(draft.Assignment, pin, true, true))],
            [.. checklists], draft.Media, draft.Checklists);

    private static WorkReport Prepare(WorkReport report, ReportDraft draft, params ReportChecklistRelease[] checklists)
    {
        var result = report.Prepare(draft, Access(draft, checklists));
        Assert.Equal(ReportStatus.Prepared, result.Status);
        return Assert.IsType<WorkReport>(result.Report);
    }

    private static (ReportChecklistPin Pin, ReportChecklistRelease Release) Checklist(
        ReportAssignment owner, int list = 31, long revision = 1, long templateRevision = 1, bool answer = true)
    {
        var version = new ChecklistVersion(owner.Context, Id(list), revision, Id(40), templateRevision,
            ChecklistKind.Inspection);
        ImmutableArray<byte> bytes = [1, 2, 3];
        var sheet = new SheetVersion(Id(41), Id(42), 1, Convert.ToHexStringLower(SHA256.HashData(bytes.AsSpan())));
        var definition = new SiteChecklist(version, [new(Id(43), "Synthetische Prüfung", FieldKind.YesNo, true)], [sheet]);
        var access = new ChecklistAccess(version, true, true, [new(version, sheet, true, true, bytes)]);
        var completion = Assert.IsType<ChecklistCompletion>(
            definition.Complete(new(version, [new(Id(43), Flag: answer)]), access).Completion);
        Assert.True(ReportDigest.TryChecklist(completion, access, out var pin));
        return (pin, new(owner, completion, access));
    }

    private static ReportRevisionChanges Compare(WorkReportVersion before, WorkReportVersion after)
    {
        var result = WorkReportRevisionComparison.Compare(before, before.Reference, after, after.Reference);
        Assert.Equal(ReportRevisionComparisonStatus.Compared, result.Status);
        return Assert.IsType<ReportRevisionChanges>(result.Changes);
    }

    private static void Unavailable(WorkReportVersion? before, ReportReference expectedBefore,
        WorkReportVersion? after, ReportReference expectedAfter)
    {
        var result = WorkReportRevisionComparison.Compare(before, expectedBefore, after, expectedAfter);
        Assert.Equal(ReportRevisionComparisonStatus.Unavailable, result.Status);
        Assert.Null(result.Changes);
    }

    [Fact]
    public void AdjacentSyntheticVersionsExposeOnlyNeutralChangesAndPreserveOriginal()
    {
        var oldChecklist = Checklist(Assignment);
        var draft = Draft() with { Media = [Photo], Checklists = [oldChecklist.Pin] };
        var first = Prepare(new(ReportId), draft, oldChecklist.Release);
        var before = first.Latest!;
        var oldReference = before.Reference;
        var newer = Assignment with
        {
            Context = Context with { PlanRevision = 9 }, EmployeeRevision = 15,
            AssignmentRevision = 18, AllocationRevision = 19
        };
        var newChecklist = Checklist(newer, revision: 2, templateRevision: 2);
        var next = Draft(1, newer) with
        {
            Work = "Testarbeit ergänzt", Result = "Testnachprüfung dokumentiert", OpenPoints = [],
            Media = [Photo, OtherPhoto], Checklists = [newChecklist.Pin]
        };
        var successor = Prepare(first, next, newChecklist.Release);
        var after = successor.Latest!;
        var changes = Compare(before, after);
        Assert.Equal(new ReportRevisionChanges(true, true, true, 1, 0,
            new(1, 0, 0), new(0, 0, 1), true, true, true, true), changes);
        Assert.Same(before, Assert.Single(first.History));
        Assert.Same(before, successor.History[0]);
        Assert.Equal(oldReference, before.Reference);
        Assert.Equal(oldReference.Digest, after.PreviousDigest);
        Assert.Equal(draft.Work, before.Work);
        Assert.Equal(draft.Result, before.Result);
        Assert.Equal(draft.OpenPoints, before.OpenPoints);
        Assert.Equal(Photo, Assert.Single(before.Media));
        Assert.Equal(oldChecklist.Pin, Assert.Single(before.Checklists));
        Assert.NotEqual(oldReference, after.Reference);
    }

    [Fact]
    public void RepeatingTheSamePairPreservesBothVersionsAndReturnsOnlyNeutralFields()
    {
        // WorkReportVersion has no timestamp. Adjacency is defined by revision and predecessor digest.
        var checklist = Checklist(Assignment);
        var first = Prepare(new(ReportId), Draft() with { Media = [Photo] });
        var second = Prepare(first, Draft(1) with
        {
            Result = "Test ergänzt", Checklists = [checklist.Pin]
        }, checklist.Release);
        var before = first.Latest!;
        var after = second.Latest!;
        var left = before.Reference;
        var right = after.Reference;
        var originals = (before.Draft, before.PreviousDigest, after.Draft, after.PreviousDigest);

        var initial = WorkReportRevisionComparison.Compare(before, left, after, right);
        var repeat = WorkReportRevisionComparison.Compare(before, left, after, right);
        Assert.Equal(new ReportRevisionComparisonResult(ReportRevisionComparisonStatus.Compared,
            new(false, true, false, 1, 1, new(0, 1, 0), new(1, 0, 0), false, false, false, false)), initial);
        Assert.Equal(initial, repeat);

        var foreign = new WorkReportVersion(Draft(1, Assignment with
            { Context = Context with { CompanyId = Id(99) } }), left.Digest);
        foreach (var (version, pin) in new[] { (foreign, foreign.Reference), (after, left) })
        {
            var rejected = WorkReportRevisionComparison.Compare(before, left, version, pin);
            Assert.Equal(new ReportRevisionComparisonResult(ReportRevisionComparisonStatus.Unavailable), rejected);
            Assert.Equal(rejected, WorkReportRevisionComparison.Compare(before, left, version, pin));
        }

        Assert.Same(before, second.History[0]);
        Assert.Same(after, second.Latest);
        Assert.Equal((left, right), (before.Reference, after.Reference));
        Assert.Equal(originals, (before.Draft, before.PreviousDigest, after.Draft, after.PreviousDigest));

        static void Shape<T>(params (string Name, Type Type)[] expected)
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Assert.DoesNotContain(typeof(T).GetFields(members), f => !f.IsPrivate);
            var properties = typeof(T).GetProperties(members).Where(p => p.GetMethod is { IsPrivate: false });
            Assert.Equal(expected.OrderBy(x => x.Name, StringComparer.Ordinal),
                properties.Select(p => (p.Name, p.PropertyType)).OrderBy(x => x.Name, StringComparer.Ordinal));
        }

        Shape<ReportRevisionComparisonResult>(("Status", typeof(ReportRevisionComparisonStatus)),
            ("Changes", typeof(ReportRevisionChanges)));
        Shape<ReportRevisionChanges>(("WorkChanged", typeof(bool)), ("ResultChanged", typeof(bool)),
            ("OpenPointsChanged", typeof(bool)), ("OpenPointsBefore", typeof(int)), ("OpenPointsAfter", typeof(int)),
            ("Media", typeof(ReportReferenceChanges)), ("Checklists", typeof(ReportReferenceChanges)),
            ("PlanRevisionChanged", typeof(bool)), ("EmployeeRevisionChanged", typeof(bool)),
            ("AssignmentRevisionChanged", typeof(bool)), ("AllocationRevisionChanged", typeof(bool)));
        Shape<ReportReferenceChanges>(("Added", typeof(int)), ("Removed", typeof(int)), ("Changed", typeof(int)));
    }

    [Fact]
    public void SameContentAndEvidencePermutationsAreNeutralButRevisionStillChanges()
    {
        var a = Checklist(Assignment);
        var b = Checklist(Assignment, list: 32);
        var initial = Draft() with { Media = [Photo, OtherPhoto], Checklists = [a.Pin, b.Pin] };
        var first = Prepare(new(ReportId), initial, a.Release, b.Release);
        var second = Prepare(first, initial with
        {
            ExpectedRevision = 1, Media = [OtherPhoto, Photo], Checklists = [b.Pin, a.Pin]
        }, b.Release, a.Release);
        var before = first.Latest!;
        var after = second.Latest!;
        Assert.Equal(new ReportRevisionChanges(false, false, false, 1, 1,
            new(0, 0, 0), new(0, 0, 0), false, false, false, false), Compare(before, after));
        Assert.NotEqual(before.Reference, after.Reference);
        Assert.Equal(before.Reference.Digest, after.PreviousDigest);
    }

    [Fact]
    public void StableKeysDistinguishReplacementFromChangedWholePin()
    {
        var oldA = Checklist(Assignment);
        var oldB = Checklist(Assignment, list: 32);
        var first = Prepare(new(ReportId), Draft() with
        {
            Media = [Photo, OtherPhoto], Checklists = [oldA.Pin, oldB.Pin]
        }, oldA.Release, oldB.Release);
        var newA = Checklist(Assignment, answer: false);
        var newC = Checklist(Assignment, list: 33);
        var photoV2 = Photo with { VersionId = Id(24), Version = 2, Digest = new string('c', 64) };
        var newPhoto = new SheetVersion(Id(25), Id(26), 1, new string('d', 64));
        var second = Prepare(first, Draft(1) with
        {
            Media = [photoV2, newPhoto], Checklists = [newA.Pin, newC.Pin]
        }, newA.Release, newC.Release);
        Assert.NotEqual(oldA.Pin.Digest, newA.Pin.Digest);
        var changes = Compare(first.Latest!, second.Latest!);
        Assert.Equal(new ReportReferenceChanges(1, 1, 1), changes.Media);
        Assert.Equal(new ReportReferenceChanges(1, 1, 1), changes.Checklists);
        Assert.False(changes.WorkChanged);
        Assert.False(changes.ResultChanged);
        Assert.False(changes.OpenPointsChanged);
    }

    [Fact]
    public void ExactOrdinalTextAndOrderedFindingsDoNotInferDefectResolution()
    {
        var initial = Draft() with { Work = "Prüfung", OpenPoints = ["a", "b", "a"] };
        var first = Prepare(new(ReportId), initial);
        var second = Prepare(first, initial with
        {
            ExpectedRevision = 1, Work = "Prüfung", Result = "funktion im Test",
            OpenPoints = ["a", "a", "b"]
        });
        var reordered = Compare(first.Latest!, second.Latest!);
        Assert.True(reordered.WorkChanged);
        Assert.True(reordered.ResultChanged);
        Assert.True(reordered.OpenPointsChanged);
        Assert.Equal(3, reordered.OpenPointsBefore);
        Assert.Equal(3, reordered.OpenPointsAfter);
        var third = Prepare(second, initial with { ExpectedRevision = 2, OpenPoints = ["a", "b"] });
        var fewer = Compare(second.Latest!, third.Latest!);
        Assert.True(fewer.OpenPointsChanged);
        Assert.Equal(3, fewer.OpenPointsBefore);
        Assert.Equal(2, fewer.OpenPointsAfter);
    }

    [Fact]
    public void MissingStaleMismatchedOrNonAdjacentReferencesAreUnavailable()
    {
        var first = Prepare(new(ReportId), Draft());
        var second = Prepare(first, Draft(1));
        var third = Prepare(second, Draft(2));
        var before = first.Latest!;
        var after = second.Latest!;
        Unavailable(null, before.Reference, after, after.Reference);
        Unavailable(before, before.Reference, null, after.Reference);
        Unavailable(before, default, after, after.Reference);
        Unavailable(before, before.Reference, after, default);
        Unavailable(before, before.Reference with { Digest = new string('0', 64) }, after, after.Reference);
        Unavailable(before, before.Reference, after, after.Reference with { Id = Id(99) });
        Unavailable(before, before.Reference, third.Latest!, third.Latest!.Reference);
        Unavailable(after, after.Reference, before, before.Reference);
        Unavailable(before, before.Reference, before, before.Reference);
        var unrelated = new WorkReportVersion(Draft(1), new string('c', 64));
        Unavailable(before, before.Reference, unrelated, unrelated.Reference);
        var otherReport = new WorkReportVersion(Draft(1) with { Id = Id(99) }, before.Reference.Digest);
        Unavailable(before, before.Reference, otherReport, otherReport.Reference);
    }

    [Fact]
    public void StableScopeAndAllRevisionCountersMustFollowWithoutRegression()
    {
        var before = Prepare(new(ReportId), Draft()).Latest!;
        var variants = new[]
        {
            Assignment with { Context = Context with { TenantId = Id(99) } },
            Assignment with { Context = Context with { CompanyId = Id(99) } },
            Assignment with { Context = Context with { BranchId = Id(99) } },
            Assignment with { Context = Context with { UserId = Id(99) } },
            Assignment with { Context = Context with { MembershipId = Id(99) } },
            Assignment with { Context = Context with { CustomerId = Id(99) } },
            Assignment with { Context = Context with { ProjectId = Id(99) } },
            Assignment with { Context = Context with { TaskId = Id(99) } },
            Assignment with { Context = Context with { PackageId = Id(99) } },
            Assignment with { Context = Context with { OrderId = Id(99) } },
            Assignment with { Context = Context with { SiteId = Id(99) } },
            Assignment with { EmployeeId = Id(99) },
            Assignment with { AppointmentId = Id(99) },
            Assignment with { AssignmentId = Id(99) },
            Assignment with { TeamId = Id(99) },
            Assignment with { Context = Context with { PlanRevision = 7 } },
            Assignment with { EmployeeRevision = 13 },
            Assignment with { AssignmentRevision = 16 },
            Assignment with { AllocationRevision = 17 }
        };
        // Deliberately malformed comparison fixtures, not created through Prepare.
        foreach (var owner in variants)
        {
            var after = new WorkReportVersion(Draft(1, owner), before.Reference.Digest);
            Unavailable(before, before.Reference, after, after.Reference);
        }
    }

    [Fact]
    public void MalformedVersionMetadataAndBoundsCannotProduceCounts()
    {
        var before = Prepare(new(ReportId), Draft()).Latest!;
        var checklist = Checklist(Assignment).Pin;
        var invalid = new[]
        {
            Draft(1) with { Work = "" },
            Draft(1) with { Result = " " },
            Draft(1) with { OpenPoints = [.. Enumerable.Repeat("x", 33)] },
            Draft(1) with { OpenPoints = [""] },
            Draft(1) with { Media = [Photo, Photo] },
            Draft(1) with { Media = [Photo, OtherPhoto with { VersionId = Photo.VersionId }] },
            Draft(1) with { Media = [Photo with { Digest = "unknown" }] },
            Draft(1) with { Checklists = [checklist, checklist] },
            Draft(1) with { Checklists = [checklist with { Digest = "unknown" }] },
            Draft(1) with { Checklists = [checklist with { Version = checklist.Version with
                { Context = Context with { SiteId = Id(99) } } }] },
            Draft(1) with { Assignment = Assignment with { EmployeeRevision = 0 } }
        };
        foreach (var draft in invalid)
        {
            var after = new WorkReportVersion(draft, before.Reference.Digest);
            Unavailable(before, before.Reference, after, after.Reference);
        }
        var invalidFirst = new WorkReportVersion(Draft(), new string('a', 64));
        var linked = new WorkReportVersion(Draft(1), invalidFirst.Reference.Digest);
        Unavailable(invalidFirst, invalidFirst.Reference, linked, linked.Reference);
        var maximum = new WorkReportVersion(Draft(long.MaxValue - 1), new string('a', 64));
        Unavailable(maximum, maximum.Reference, maximum, maximum.Reference);
    }
}
