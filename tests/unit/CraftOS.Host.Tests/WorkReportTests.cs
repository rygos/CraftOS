using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using CraftOS.FieldService;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class WorkReportTests
{
    private static Guid Id(int n) => Guid.Parse($"00000000-0000-4000-8000-{n:x12}");
    private static readonly WorkContext Context = new(Id(1), Id(2), Id(3), Id(4), Id(5), Id(6), Id(7),
        8, Id(9), Id(10), Id(11), Id(12));
    private static readonly ReportAssignment Assignment = new(Context, Id(13), 14, Id(15), Id(16), 17, 18, null);
    private static readonly Guid ReportId = Id(19);
    private static readonly SheetVersion Photo = new(Id(20), Id(21), 1, new string('a', 64));
    private static readonly SheetVersion OtherPhoto = new(Id(22), Id(23), 2, new string('b', 64));

    private static ReportDraft Draft(ReportAssignment? assignment = null) =>
        new(ReportId, 0, assignment ?? Assignment, "Pumpe geprüft", "Funktion im Test wiederhergestellt",
            ["Nachprüfung ausstehend"], [], []);

    private static ReportAccess Access(ReportAssignment? assignment = null) =>
        new(assignment ?? Assignment, true, true, [], [], [], []);

    private static WorkReport Prepared(ReportPreparation result)
    {
        Assert.Equal(ReportStatus.Prepared, result.Status);
        return Assert.IsType<WorkReport>(result.Report);
    }

    private static void Refused(ReportStatus expected, WorkReport report, ReportDraft draft, ReportAccess? access)
    {
        var result = report.Prepare(draft, access);
        Assert.Equal(expected, result.Status);
        Assert.Null(result.Report);
    }

    private static (ReportChecklistPin Pin, ReportChecklistRelease Release) Checklist(bool answer = true,
        long revision = 1, ReportAssignment? owner = null)
    {
        var scope = owner ?? Assignment;
        var version = new ChecklistVersion(scope.Context, Id(31), revision, Id(32), revision + 1, ChecklistKind.Inspection);
        ImmutableArray<byte> bytes = [1, 2, 3];
        var digest = Convert.ToHexStringLower(SHA256.HashData(bytes.AsSpan()));
        var sheet = new SheetVersion(Id(33), Id(34), 1, digest);
        var definition = new SiteChecklist(version, [new(Id(35), "Testantwort", FieldKind.YesNo, true)], [sheet]);
        var access = new ChecklistAccess(version, true, true, [new(version, sheet, true, true, bytes)]);
        var completion = Assert.IsType<ChecklistCompletion>(
            definition.Complete(new(version, [new(Id(35), Flag: answer)]), access).Completion);
        Assert.True(ReportDigest.TryChecklist(completion, access, out var pin));
        return (pin, new(scope, completion, access));
    }

    [Fact]
    public void SyntheticHeatingReportIsPreparedNotAcceptedAndHistoryIsImmutable()
    {
        var empty = new WorkReport(ReportId);
        var draft = Draft();
        var report = Prepared(empty.Prepare(draft, Access()));
        var first = Assert.Single(report.History);
        Assert.Empty(empty.History);
        Assert.Null(first.PreviousDigest);
        Assert.Equal(ReportId, first.Reference.Id);
        Assert.Equal(1, first.Reference.Revision);
        Assert.True(ReportDigest.Valid(first.Reference.Digest));
        Assert.Equal("56b51f048ed286a4bb424ad057710370dcd86e875ada54a713f6b6986af2e99d", first.Reference.Digest);
        Assert.Equal(draft.Work, first.Work);
        Assert.Equal(draft.Result, first.Result);
        Assert.Equal("Nachprüfung ausstehend", Assert.Single(first.OpenPoints));
        Assert.Equal(ReportStatus.Prepared, report.CheckCurrent(first.Reference, Access()));
        Assert.Equal(ReportStatus.Denied, report.CheckCurrent(first.Reference, null));

        // A correction is another candidate, not confirmation of the earlier
        // text. Even an identical correction obtains a different version hash.
        var corrected = draft with { ExpectedRevision = 1, Result = "Nachprüfung dokumentiert", OpenPoints = [] };
        var next = Prepared(report.Prepare(corrected, Access()));
        Assert.Equal(2, next.History.Length);
        var latest = Assert.IsType<WorkReportVersion>(next.Latest);
        Assert.Equal(2, latest.Reference.Revision);
        Assert.Equal(first.Reference.Digest, latest.PreviousDigest);
        Assert.NotEqual(first.Reference.Digest, latest.Reference.Digest);
        Assert.Equal(first, Assert.Single(report.History));
        Assert.Equal(report.History[0], next.History[0]);
        Assert.Equal(draft.Result, next.History[0].Result);
        Assert.Equal(ReportStatus.Conflict, next.CheckCurrent(first.Reference, Access()));
        Assert.Equal(ReportStatus.Conflict, next.CheckCurrent(latest.Reference with { Digest = new string('0', 64) }, Access()));
        Refused(ReportStatus.Conflict, next, corrected, Access());
    }

    [Fact]
    public void ReportReusesOnlyCurrentlyReleasedExactDocumentAndChecklistPins()
    {
        var (pin, release) = Checklist();
        var draft = Draft() with { Media = [Photo], Checklists = [pin] };
        var access = Access() with
        {
            Media = [new(Assignment, Photo, true, true)],
            Checklists = [release], RequiredMedia = [Photo], RequiredChecklists = [pin]
        };
        var empty = new WorkReport(ReportId);
        var report = Prepared(empty.Prepare(draft, access));
        var version = report.Latest!;
        Assert.Equal(Photo, Assert.Single(version.Media));
        Assert.Equal(pin, Assert.Single(version.Checklists));
        Refused(ReportStatus.Incomplete, empty, draft with { Media = [] }, access);
        Refused(ReportStatus.Incomplete, empty, draft with { Checklists = [] }, access);
        Refused(ReportStatus.Denied, empty, draft, access with { Media = [] });
        Refused(ReportStatus.Denied, empty, draft, access with { Media = [access.Media[0] with { Ready = false }] });
        Refused(ReportStatus.Denied, empty, draft, access with { Media = [access.Media[0] with { MayRead = false }] });
        Refused(ReportStatus.Denied, empty, draft, access with
        {
            Media = [access.Media[0] with { Version = Photo with { Version = 2, VersionId = Id(24) } }]
        });
        Refused(ReportStatus.Denied, empty, draft, access with { Media = [access.Media[0] with { For = Assignment with { AssignmentRevision = 99 } }] });
        Refused(ReportStatus.Denied, empty, draft, access with { Checklists = [] });
        var changed = Checklist(false);
        Assert.NotEqual(pin.Digest, changed.Pin.Digest);
        Refused(ReportStatus.Denied, empty, draft, access with { Checklists = [changed.Release] });
        Refused(ReportStatus.Denied, empty, draft, access with
        {
            Checklists = [release with { Access = release.Access with { Assigned = false } }]
        });
        var revoked = access with
        {
            Checklists = [release with { Access = release.Access with { Sheets = [release.Access.Sheets[0] with { Released = false }] } }]
        };
        Assert.Equal(ReportStatus.Denied, report.CheckCurrent(version.Reference, revoked));
        Assert.Equal(pin, Assert.Single(report.Latest!.Checklists)); // immutable, not implicitly deleted
        Assert.Equal(ReportStatus.Prepared, report.CheckCurrent(version.Reference, access));
    }

    [Fact]
    public void DigestIsStableForSameEvidenceRegardlessOfReleaseOrderOrCulture()
    {
        var (pin, release) = Checklist();
        var draft = Draft() with { Media = [Photo, OtherPhoto], Checklists = [pin] };
        var authority = Access() with
        {
            Media = [new(Assignment, Photo, true, true), new(Assignment, OtherPhoto, true, true)],
            Checklists = [release]
        };
        var priorCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var first = Prepared(new WorkReport(ReportId).Prepare(draft, authority)).Latest!;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var same = Prepared(new WorkReport(ReportId).Prepare(
                draft with { Media = [OtherPhoto, Photo] },
                authority with { Media = [authority.Media[1], authority.Media[0]] })).Latest!;
            Assert.Equal(first.Reference, same.Reference);
            foreach (var changed in new[]
            {
                draft with { Work = draft.Work + "!" }, draft with { Result = draft.Result + "!" },
                draft with { OpenPoints = ["a", "bc"] }, draft with { OpenPoints = ["ab", "c"] },
                draft with { Media = [Photo] }, draft with { Checklists = [] }
            })
            {
                var other = Prepared(new WorkReport(ReportId).Prepare(changed, authority)).Latest!;
                Assert.NotEqual(first.Reference.Digest, other.Reference.Digest);
            }
            var splitA = Prepared(new WorkReport(ReportId).Prepare(draft with { OpenPoints = ["a", "bc"] }, authority)).Latest!;
            var splitB = Prepared(new WorkReport(ReportId).Prepare(draft with { OpenPoints = ["ab", "c"] }, authority)).Latest!;
            Assert.NotEqual(splitA.Reference.Digest, splitB.Reference.Digest);
        }
        finally { CultureInfo.CurrentCulture = priorCulture; }
    }

    [Fact]
    public void EachScopeAndRevisionMustMatchCurrentTrustedAssignment()
    {
        var report = new WorkReport(ReportId);
        var draft = Draft();
        var variants = new[]
        {
            Assignment with { Context = Context with { TenantId = Id(100) } },
            Assignment with { Context = Context with { CompanyId = Id(100) } },
            Assignment with { Context = Context with { BranchId = Id(100) } },
            Assignment with { Context = Context with { UserId = Id(100) } },
            Assignment with { Context = Context with { MembershipId = Id(100) } },
            Assignment with { Context = Context with { CustomerId = Id(100) } },
            Assignment with { Context = Context with { ProjectId = Id(100) } },
            Assignment with { Context = Context with { PlanRevision = 9 } },
            Assignment with { Context = Context with { TaskId = Id(100) } },
            Assignment with { Context = Context with { PackageId = Id(100) } },
            Assignment with { Context = Context with { OrderId = Id(100) } },
            Assignment with { Context = Context with { SiteId = Id(100) } },
            Assignment with { EmployeeId = Id(100) }, Assignment with { EmployeeRevision = 15 },
            Assignment with { AppointmentId = Id(100) }, Assignment with { AssignmentId = Id(100) },
            Assignment with { AssignmentRevision = 19 }, Assignment with { AllocationRevision = 19 },
            Assignment with { TeamId = Id(100) }
        };
        foreach (var other in variants)
        {
            Refused(ReportStatus.Denied, report, draft, Access(other));
            Refused(ReportStatus.Denied, report, Draft(other), Access());
        }
        Refused(ReportStatus.Denied, report, draft, null);
        Refused(ReportStatus.Denied, report, draft, Access() with { Assigned = false });
        Refused(ReportStatus.Denied, report, draft, Access() with { MayPrepare = false });

        var first = Prepared(report.Prepare(draft, Access()));
        var newer = Assignment with { Context = Context with { PlanRevision = 9 }, AssignmentRevision = 18 };
        Assert.Equal(ReportStatus.Denied, first.CheckCurrent(first.Latest!.Reference, Access(newer)));
        var corrected = Prepared(first.Prepare(Draft(newer) with { ExpectedRevision = 1 }, Access(newer)));
        Assert.Equal(newer, corrected.Latest!.Assignment);
        Refused(ReportStatus.Conflict, corrected, draft with { ExpectedRevision = 2 }, Access());
        var changedBranch = Assignment with { Context = Context with { BranchId = Id(100) } };
        Refused(ReportStatus.Conflict, first, Draft(changedBranch) with { ExpectedRevision = 1 }, Access(changedBranch));
    }

    [Fact]
    public void LaterMediaChecklistAndSiteRevisionNeverRewriteHistoricalConfirmationReference()
    {
        // #330 later acceptance fixture: this variable is only a pinned
        // reference for a future signature, not a signature or access grant.
        var (oldPin, oldRelease) = Checklist();
        var oldDraft = Draft() with { Media = [Photo], Checklists = [oldPin] };
        var oldAccess = Access() with
        {
            Media = [new(Assignment, Photo, true, true)], Checklists = [oldRelease]
        };
        var report = Prepared(new WorkReport(ReportId).Prepare(oldDraft, oldAccess));
        var historical = Assert.IsType<WorkReportVersion>(report.Latest);
        var pinned = historical.Reference;
        Assert.Equal(ReportStatus.Prepared, report.CheckCurrent(pinned, oldAccess));
        // Photo B is not ready yet and must not enter the earlier candidate.
        Refused(ReportStatus.Denied, report, oldDraft with { ExpectedRevision = 1, Media = [Photo, OtherPhoto] },
            oldAccess with { Media = [oldAccess.Media[0], new(Assignment, OtherPhoto, false, true)] });

        // The current project plan changes (e.g. the display name for the
        // same SiteId); display labels are not part of this internal DTO.
        var current = Assignment with { Context = Context with { PlanRevision = 9 } };
        var (newPin, newRelease) = Checklist(revision: 2, owner: current);
        var currentAccess = Access(current) with
        {
            Media = [new(current, Photo, true, true), new(current, OtherPhoto, true, true)],
            Checklists = [newRelease]
        };
        Assert.Equal(ReportStatus.Denied, report.CheckCurrent(pinned, currentAccess));
        var successor = Prepared(report.Prepare(oldDraft with
        {
            ExpectedRevision = 1, Assignment = current, Media = [Photo, OtherPhoto], Checklists = [newPin]
        }, currentAccess));
        Assert.Equal(pinned, successor.History[0].Reference);
        Assert.Equal(oldDraft.Work, successor.History[0].Work);
        Assert.Equal(oldDraft.Result, successor.History[0].Result);
        Assert.Equal("Nachprüfung ausstehend", Assert.Single(successor.History[0].OpenPoints));
        Assert.Equal(Photo, Assert.Single(successor.History[0].Media));
        Assert.Equal(oldPin, Assert.Single(successor.History[0].Checklists));
        Assert.Equal(Context.SiteId, successor.History[0].Assignment.Context.SiteId);
        var latest = Assert.IsType<WorkReportVersion>(successor.Latest);
        Assert.Equal(2, latest.Reference.Revision);
        Assert.Equal(2, latest.Media.Length);
        Assert.Equal(newPin, Assert.Single(latest.Checklists));
        Assert.NotEqual(pinned.Digest, latest.Reference.Digest);
        Assert.Equal(ReportStatus.Conflict, successor.CheckCurrent(pinned, currentAccess));
        Assert.Equal(ReportStatus.Prepared, successor.CheckCurrent(latest.Reference, currentAccess));
        Assert.Equal(pinned, Assert.Single(report.History).Reference);
    }

    [Fact]
    public void MissingMalformedAmbiguousOrUnsupportedEvidenceCannotPrepare()
    {
        var empty = new WorkReport(ReportId);
        var draft = Draft();
        foreach (var incomplete in new[]
        {
            draft with { Work = "" }, draft with { Result = " " },
            draft with { OpenPoints = default }, draft with { Media = default }, draft with { Checklists = default }
        }) Refused(ReportStatus.Incomplete, empty, incomplete, Access());
        foreach (var invalid in new[]
        {
            draft with { Work = "abc\0def" }, draft with { Work = "\ud800" },
            draft with { Result = new string('ä', 3000) },
            draft with { OpenPoints = [""] }, draft with { OpenPoints = [.. Enumerable.Repeat("x", 33)] },
            draft with { Assignment = Assignment with { EmployeeRevision = 0 } },
            draft with { Assignment = Assignment with { TeamId = Guid.Empty } },
            draft with { Media = [Photo, Photo] },
            draft with { Media = [Photo, OtherPhoto with { VersionId = Photo.VersionId }] },
            draft with { Media = [Photo with { Digest = "unknown" }] },
            draft with { Checklists = [default] }
        }) Refused(ReportStatus.Invalid, empty, invalid, Access(invalid.Assignment));

        Refused(ReportStatus.Denied, empty, draft with { Media = [Photo] }, Access());
        Refused(ReportStatus.Denied, empty, draft, Access() with
        {
            Media = [new(Assignment, Photo, true, true), new(Assignment, Photo, true, true)]
        });
        Refused(ReportStatus.Incomplete, empty, draft, Access() with
        {
            Media = [new(Assignment, Photo, true, true)], RequiredMedia = [Photo]
        });
        Assert.Empty(empty.History);
    }
}
