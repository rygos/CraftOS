using System.Collections.Immutable;
using CraftOS.FieldService;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class ConstructionDiaryTests
{
    private static Guid Id(int n) => Guid.Parse($"00000000-0000-4000-8000-{n:x12}");
    private static readonly WorkContext Context = new(Id(1), Id(2), Id(3), Id(4), Id(5), Id(6), Id(7),
        8, Id(9), Id(10), Id(11), Id(12));
    private static readonly ReportAssignment Assignment = new(Context, Id(13), 14, Id(15), Id(16), 17, 18, null);
    private static readonly Guid DiaryId = Id(19);
    private static readonly DateOnly Day = new(2026, 12, 24);

    private static DateTime Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static DiaryDayScope Scope(ReportAssignment? assignment = null, DateOnly? date = null)
    {
        var day = date ?? Day;
        Assert.True(DiaryDayScope.TryBerlinWindow(day, out var start, out var end));
        return new(assignment ?? Assignment, day, start, end);
    }

    private static DiaryDraft Draft(DiaryDayScope? scope = null)
    {
        var day = scope ?? Scope();
        return new(new(DiaryId, 0, null), day, "Heizungsinstallation im Test",
            [new(Id(20), day.StartUtc.AddHours(8), day.StartUtc.AddHours(9),
                "Zugang gesperrt", "Montagebeginn verzögert")]);
    }

    // Only tests synthesize the independently resolved observation; production
    // construction and authorization of this input remain intentionally absent.
    private static DiaryPreparationBasis Basis(DiaryDraft draft) => new(draft.Expected, draft.Scope);

    private static ConstructionDiary Prepared(DiaryPreparation result)
    {
        Assert.Equal(DiaryStatus.Provisional, result.Status);
        return Assert.IsType<ConstructionDiary>(result.Candidate);
    }

    private static void Refused(DiaryStatus expected, ConstructionDiary diary, DiaryDraft? draft,
        DiaryPreparationBasis? basis)
    {
        var result = diary.Prepare(draft, basis);
        Assert.Equal(expected, result.Status);
        Assert.Null(result.Candidate);
    }

    [Fact]
    public void SyntheticDayAndObstructionBecomeOnlyAnImmutableProvisionalCandidate()
    {
        var diary = new ConstructionDiary(DiaryId);
        var draft = Draft();
        var candidate = Prepared(diary.Prepare(draft, Basis(draft)));
        Assert.Empty(diary.History);
        Assert.Equal(new DiaryHead(DiaryId, 0, null), diary.Head);
        var first = Assert.Single(candidate.History);
        Assert.Equal(first.Head, candidate.Head);
        Assert.Equal(DiaryId, first.Head.Id);
        Assert.Equal(1, first.Head.Revision);
        Assert.True(ReportDigest.Valid(first.Head.Digest));
        Assert.Null(first.PreviousDigest);
        Assert.Equal(draft.Scope, first.Scope);
        Assert.Equal(draft.Summary, first.Summary);
        Assert.Equal(draft.Obstructions[0], Assert.Single(first.Obstructions));
        Assert.Equal(DiaryWeather.Unknown, first.Weather);

        var correction = draft with { Expected = first.Head, Summary = "Zugang wieder möglich" };
        var next = Prepared(candidate.Prepare(correction, Basis(correction)));
        Assert.Equal(2, next.History.Length);
        Assert.Same(first, Assert.Single(candidate.History));
        Assert.Same(first, next.History[0]);
        Assert.Equal(draft.Summary, first.Summary);
        var latest = Assert.IsType<DiaryDayVersion>(next.Latest);
        Assert.Equal(2, latest.Head.Revision);
        Assert.Equal(first.Head.Digest, latest.PreviousDigest);
        Assert.NotEqual(first.Head.Digest, latest.Head.Digest);
        Assert.Equal(correction.Summary, latest.Summary);
        Assert.Equal(DiaryWeather.Unknown, latest.Weather);
        var unchangedCorrection = correction with { Expected = latest.Head };
        var third = Prepared(next.Prepare(unchangedCorrection, Basis(unchangedCorrection)));
        var thirdLatest = Assert.IsType<DiaryDayVersion>(third.Latest);
        Assert.NotEqual(latest.Head.Digest, thirdLatest.Head.Digest);
        Assert.Equal(latest.Head.Digest, thirdLatest.PreviousDigest);
        Assert.Equal(2, next.History.Length);
        Refused(DiaryStatus.Conflict, next, correction, Basis(correction));
        Refused(DiaryStatus.Conflict, candidate, correction,
            Basis(correction) with { Head = new(DiaryId, 0, null) });
        var forged = correction with { Expected = correction.Expected with { Digest = new string('0', 64) } };
        Refused(DiaryStatus.Conflict, candidate, forged, Basis(forged));
    }

    [Fact]
    public void BerlinDayUsesActualUtcMidnightBoundsAcrossDstAndRejectsUnsupportedDates()
    {
        Assert.True(DiaryDayScope.TryBerlinWindow(new(2026, 3, 29), out var springStart, out var springEnd));
        Assert.Equal(Utc(2026, 3, 28, 23), springStart);
        Assert.Equal(Utc(2026, 3, 29, 22), springEnd);
        Assert.Equal(TimeSpan.FromHours(23), springEnd - springStart);
        Assert.True(DiaryDayScope.TryBerlinWindow(new(2026, 10, 25), out var fallStart, out var fallEnd));
        Assert.Equal(Utc(2026, 10, 24, 22), fallStart);
        Assert.Equal(Utc(2026, 10, 25, 23), fallEnd);
        Assert.Equal(TimeSpan.FromHours(25), fallEnd - fallStart);
        Assert.False(DiaryDayScope.TryBerlinWindow(new(1999, 12, 31), out _, out _));
        Assert.False(DiaryDayScope.TryBerlinWindow(new(2200, 1, 1), out _, out _));

        var draft = Draft(Scope(date: new DateOnly(2026, 10, 25)));
        // Two local 02:30 occurrences are two distinct concrete UTC times.
        var first = new DiaryObstruction(Id(21), Utc(2026, 10, 25, 0, 30), Utc(2026, 10, 25, 0, 45),
            "Erste Beobachtung", "Zugang verzögert");
        var second = first with { Id = Id(22), StartUtc = Utc(2026, 10, 25, 1, 30),
            EndUtc = Utc(2026, 10, 25, 1, 45), Cause = "Zweite Beobachtung" };
        draft = draft with { Obstructions = [second, first] };
        var version = Prepared(new ConstructionDiary(DiaryId).Prepare(draft, Basis(draft))).Latest!;
        Assert.Equal(new[] { first, second }, version.Obstructions.ToArray());
    }

    [Fact]
    public void ObstructionsAreHalfOpenWithinExactDayAndCanonicalWithoutInventingDuration()
    {
        var diary = new ConstructionDiary(DiaryId);
        var draft = Draft();
        var start = draft.Scope.StartUtc;
        var end = draft.Scope.EndUtc;
        var first = new DiaryObstruction(Id(21), start, start.AddTicks(1), "Ursache A", "Auswirkung A");
        var adjacent = new DiaryObstruction(Id(22), first.EndUtc, start.AddHours(1), "Ursache B", "Auswirkung B");
        var overlapping = new DiaryObstruction(Id(23), start, start.AddMinutes(1), "Ursache C", "Auswirkung C");
        var last = new DiaryObstruction(Id(24), end.AddTicks(-1), end, "Ursache D", "Auswirkung D");
        var ordered = draft with { Obstructions = [first, overlapping, adjacent, last] };
        var reversed = draft with { Obstructions = [last, adjacent, overlapping, first] };
        var version = Prepared(diary.Prepare(ordered, Basis(ordered))).Latest!;
        var same = Prepared(diary.Prepare(reversed, Basis(reversed))).Latest!;
        Assert.Equal(version.Head, same.Head);
        Assert.Equal(ordered.Obstructions.ToArray(), version.Obstructions.ToArray());
        foreach (var changedEntry in new[]
        {
            first with { Id = Id(80) },
            first with { EndUtc = first.EndUtc.AddTicks(1) },
            first with { Cause = "Andere Ursache" },
            first with { Impact = "Andere Auswirkung" }
        })
        {
            var changed = ordered with { Obstructions = [changedEntry, overlapping, adjacent, last] };
            Assert.NotEqual(version.Head.Digest,
                Prepared(diary.Prepare(changed, Basis(changed))).Latest!.Head.Digest);
        }

        foreach (var invalid in new[]
        {
            first with { StartUtc = start.AddTicks(-1) },
            last with { EndUtc = end.AddTicks(1) },
            last with { StartUtc = end, EndUtc = end.AddTicks(1) },
            first with { EndUtc = first.StartUtc },
            first with { EndUtc = first.StartUtc.AddTicks(-1) },
            first with { StartUtc = DateTime.SpecifyKind(first.StartUtc, DateTimeKind.Unspecified) },
            first with { EndUtc = DateTime.SpecifyKind(first.EndUtc, DateTimeKind.Local) }
        })
        {
            var bad = draft with { Obstructions = [invalid] };
            Refused(DiaryStatus.Invalid, diary, bad, Basis(bad));
        }
    }

    [Fact]
    public void MissingAuthorityWrongScopeAndMalformedDayCannotPrepare()
    {
        var diary = new ConstructionDiary(DiaryId);
        var draft = Draft();
        Refused(DiaryStatus.Blocked, diary, draft, null);
        Refused(DiaryStatus.Invalid, diary, null, Basis(draft));
        var context = Assignment.Context;
        foreach (var other in new[]
        {
            Assignment with { Context = context with { TenantId = Id(60) } },
            Assignment with { Context = context with { CompanyId = Id(60) } },
            Assignment with { Context = context with { BranchId = Id(60) } },
            Assignment with { Context = context with { UserId = Id(60) } },
            Assignment with { Context = context with { MembershipId = Id(60) } },
            Assignment with { Context = context with { CustomerId = Id(60) } },
            Assignment with { Context = context with { ProjectId = Id(60) } },
            Assignment with { Context = context with { PlanRevision = context.PlanRevision + 1 } },
            Assignment with { Context = context with { TaskId = Id(60) } },
            Assignment with { Context = context with { PackageId = Id(60) } },
            Assignment with { Context = context with { OrderId = Id(60) } },
            Assignment with { Context = context with { SiteId = Id(60) } },
            Assignment with { EmployeeId = Id(60) },
            Assignment with { EmployeeRevision = Assignment.EmployeeRevision + 1 },
            Assignment with { AppointmentId = Id(60) },
            Assignment with { AssignmentId = Id(60) },
            Assignment with { AssignmentRevision = Assignment.AssignmentRevision + 1 },
            Assignment with { AllocationRevision = Assignment.AllocationRevision + 1 },
            Assignment with { TeamId = Id(60) }
        })
            Refused(DiaryStatus.Blocked, diary, draft, Basis(draft) with { Scope = Scope(other) });
        Refused(DiaryStatus.Blocked, diary, draft, Basis(draft) with { Scope = Scope(date: Day.AddDays(1)) });
        Refused(DiaryStatus.Blocked, diary, draft, Basis(draft) with { Head = new(Id(60), 0, null) });
        foreach (var malformed in new[]
        {
            draft.Scope with { StartUtc = draft.Scope.StartUtc.AddTicks(1) },
            draft.Scope with { EndUtc = draft.Scope.EndUtc.AddHours(-1) },
            draft.Scope with { StartUtc = DateTime.SpecifyKind(draft.Scope.StartUtc, DateTimeKind.Unspecified) },
            draft.Scope with { EndUtc = DateTime.SpecifyKind(draft.Scope.EndUtc, DateTimeKind.Local) },
            draft.Scope with { Assignment = Assignment with { EmployeeRevision = 0 } }
        })
        {
            Refused(DiaryStatus.Blocked, diary, draft, Basis(draft) with { Scope = malformed });
            Refused(DiaryStatus.Invalid, diary, draft with { Scope = malformed }, Basis(draft));
        }
    }

    [Fact]
    public void CorrectionNeedsExactCurrentHeadAndMonotoneSameAssignmentAndDay()
    {
        var draft = Draft();
        var first = Prepared(new ConstructionDiary(DiaryId).Prepare(draft, Basis(draft)));
        var newer = Assignment with
        {
            Context = Assignment.Context with { PlanRevision = Assignment.Context.PlanRevision + 1 },
            EmployeeRevision = Assignment.EmployeeRevision + 1,
            AssignmentRevision = Assignment.AssignmentRevision + 1,
            AllocationRevision = Assignment.AllocationRevision + 1
        };
        var correction = draft with { Expected = first.Head, Scope = Scope(newer) };
        var second = Prepared(first.Prepare(correction, Basis(correction)));
        Assert.Equal(correction.Scope, second.Latest!.Scope);
        Assert.Equal(draft.Scope, second.History[0].Scope);
        foreach (var older in new[]
        {
            newer with { Context = newer.Context with { PlanRevision = Assignment.Context.PlanRevision } },
            newer with { EmployeeRevision = Assignment.EmployeeRevision },
            newer with { AssignmentRevision = Assignment.AssignmentRevision },
            newer with { AllocationRevision = Assignment.AllocationRevision },
            newer with { Context = newer.Context with { BranchId = Id(60) } },
            newer with { Context = newer.Context with { OrderId = Id(60) } },
            newer with { Context = newer.Context with { SiteId = Id(60) } },
            newer with { EmployeeId = Id(60) },
            newer with { TeamId = Id(60) }
        })
        {
            var bad = correction with { Expected = second.Head, Scope = Scope(older) };
            Refused(DiaryStatus.Conflict, second, bad, Basis(bad));
        }
        var otherDay = Draft(Scope(newer, Day.AddDays(1))) with { Expected = second.Head };
        Refused(DiaryStatus.Conflict, second, otherDay, Basis(otherDay));
    }

    [Fact]
    public void UnknownWeatherAndExplicitNoObstructionsAreAllowedButMissingOrInvalidTextIsNot()
    {
        var diary = new ConstructionDiary(DiaryId);
        var draft = Draft();
        var none = draft with { Obstructions = [] };
        var prepared = Prepared(diary.Prepare(none, Basis(none))).Latest!;
        Assert.Empty(prepared.Obstructions);
        Assert.Equal(DiaryWeather.Unknown, prepared.Weather);
        Refused(DiaryStatus.Incomplete, diary, draft with { Obstructions = default }, Basis(draft));
        Refused(DiaryStatus.Incomplete, diary, draft with { Summary = " " }, Basis(draft));
        foreach (var summary in new[] { new string('x', 4097), new string('ä', 2049), "nicht\0zulässig", "\uD800" })
            Refused(DiaryStatus.Invalid, diary, draft with { Summary = summary }, Basis(draft));

        var obstruction = draft.Obstructions[0];
        foreach (var bad in new[]
        {
            obstruction with { Id = Guid.Empty },
            obstruction with { Cause = "" },
            obstruction with { Cause = new string('ä', 257) },
            obstruction with { Cause = "nicht\0zulässig" },
            obstruction with { Impact = " " },
            obstruction with { Impact = new string('x', 1025) },
            obstruction with { Impact = "\uD800" }
        })
            Refused(DiaryStatus.Invalid, diary, draft with { Obstructions = [bad] }, Basis(draft));
        Refused(DiaryStatus.Invalid, diary, draft with { Obstructions = [obstruction, obstruction] }, Basis(draft));
        var exactBytes = draft with
        {
            Summary = new string('ä', 2048),
            Obstructions = [obstruction with { Cause = new string('ä', 256), Impact = new string('ä', 512) }]
        };
        Assert.Equal(exactBytes.Summary, Prepared(diary.Prepare(exactBytes, Basis(draft))).Latest!.Summary);
        var sixtyFour = Enumerable.Range(100, 64).Select(i => obstruction with { Id = Id(i) }).ToImmutableArray();
        Assert.Equal(64, Prepared(diary.Prepare(draft with { Obstructions = sixtyFour }, Basis(draft))).Latest!.Obstructions.Length);
        Refused(DiaryStatus.Invalid, diary, draft with { Obstructions = sixtyFour.Add(obstruction) }, Basis(draft));
    }

    [Fact]
    public void ManualWeatherIsUnconfirmedAndBoundToAnImmutableRevision()
    {
        var diary = new ConstructionDiary(DiaryId);
        var draft = Draft();
        var manual = new ManualDiaryWeather(draft.Expected, draft.Scope, draft.Scope.StartUtc, "Leichter Regen");
        var input = draft with { Observation = manual };
        var candidate = Prepared(diary.Prepare(input, Basis(input)));
        var first = Assert.Single(candidate.History);
        Assert.Equal(DiaryWeather.ManualUnconfirmed, first.Weather);
        Assert.Equal(manual, first.Observation);
        Assert.Equal(Context.SiteId, first.Observation!.Scope.Assignment.Context.SiteId);
        Assert.Empty(diary.History);
        foreach (var other in new ManualDiaryWeather?[]
        {
            null, manual with { ObservedUtc = manual.ObservedUtc.AddTicks(1) },
            manual with { Description = "Schnee" }
        })
        {
            var changed = Prepared(diary.Prepare(input with { Observation = other }, Basis(input)));
            Assert.NotEqual(first.Head.Digest, changed.Head.Digest);
        }

        var correction = input with { Expected = first.Head };
        var stale = Prepared(candidate.Prepare(correction, Basis(correction)));
        Assert.Equal(DiaryWeather.Unknown, stale.Latest!.Weather);
        Assert.Null(stale.Latest.Observation);
        var revised = manual with { Expected = first.Head, Description = "Nieselregen" };
        var second = Prepared(candidate.Prepare(correction with { Observation = revised }, Basis(correction)));
        Assert.Equal(revised, second.Latest!.Observation);
        Assert.Equal(first.Head.Digest, second.Latest.PreviousDigest);
        Assert.Same(first, second.History[0]);
        Assert.Equal("Leichter Regen", first.Observation.Description);
        Refused(DiaryStatus.Blocked, diary, input, null);
        Refused(DiaryStatus.Blocked, diary, input, Basis(input) with { Scope = Scope(date: Day.AddDays(1)) });
    }

    [Fact]
    public void UnusableManualWeatherLeavesTheReportProvisionalAndUnknown()
    {
        var diary = new ConstructionDiary(DiaryId);
        var draft = Draft();
        var original = Prepared(diary.Prepare(draft, Basis(draft))).Head;
        // Original v1 encoding of the synthetic Draft() without weather.
        Assert.Equal("8e56dab23f8094c57dc1e22c8c995c52053adc78d14c12d8c12724fa0da3f83e", original.Digest);
        var day = draft.Scope;
        var manual = new ManualDiaryWeather(draft.Expected, day, day.StartUtc, "Wind");
        foreach (var unusable in new[]
        {
            manual with { Scope = Scope(Assignment with { Context = Context with { SiteId = Context.BranchId } }) },
            manual with { Scope = Scope(Assignment with { AssignmentRevision = 20 }) },
            manual with { Scope = Scope(date: Day.AddDays(1)) },
            manual with { Scope = day with { StartUtc = DateTime.SpecifyKind(day.StartUtc, DateTimeKind.Local) } },
            manual with { ObservedUtc = day.StartUtc.AddTicks(-1) },
            manual with { ObservedUtc = day.EndUtc },
            manual with { ObservedUtc = DateTime.SpecifyKind(day.StartUtc, DateTimeKind.Unspecified) },
            manual with { ObservedUtc = DateTime.SpecifyKind(day.StartUtc, DateTimeKind.Local) },
            manual with { Description = "" },
            manual with { Description = " " },
            manual with { Description = "\uFEFF" },
            manual with { Description = " \uFEFF " },
            manual with { Description = "\u00A0\uFEFF\t\uFEFF\u3000" },
            manual with { Description = null! },
            manual with { Description = "Wind\0" },
            manual with { Description = "\uD800" },
            manual with { Description = new string('ä', 257) }
        })
        {
            var result = Prepared(diary.Prepare(draft with { Observation = unusable }, Basis(draft)));
            Assert.Equal(original, result.Head);
            Assert.Equal(DiaryWeather.Unknown, result.Latest!.Weather);
            Assert.Null(result.Latest.Observation);
        }
        var padded = manual with { Description = " \uFEFFWind\uFEFF " };
        Assert.Equal(padded, Prepared(diary.Prepare(draft with { Observation = padded }, Basis(draft))).Latest!.Observation);
        var last = manual with { ObservedUtc = day.EndUtc.AddTicks(-1), Description = new string('ä', 256) };
        Assert.Equal(last, Prepared(diary.Prepare(draft with { Observation = last }, Basis(draft))).Latest!.Observation);
    }

    [Fact]
    public void InvalidHeadAndMissingIdentityCannotBecomeRevision()
    {
        Assert.Throws<ArgumentException>(() => new ConstructionDiary(Guid.Empty));
        var diary = new ConstructionDiary(DiaryId);
        var draft = Draft();
        foreach (var invalid in new[]
        {
            new DiaryHead(Guid.Empty, 0, null),
            new DiaryHead(DiaryId, -1, null),
            new DiaryHead(DiaryId, 0, new string('a', 64)),
            new DiaryHead(DiaryId, 1, null),
            new DiaryHead(DiaryId, 1, new string('A', 64)),
            new DiaryHead(DiaryId, 1, new string('a', 63))
        })
        {
            Refused(DiaryStatus.Blocked, diary, draft, Basis(draft) with { Head = invalid });
            Refused(DiaryStatus.Invalid, diary, draft with { Expected = invalid }, Basis(draft));
        }
        Refused(DiaryStatus.Blocked, diary, draft with { Expected = new(Id(60), 0, null) }, Basis(draft));
        Refused(DiaryStatus.Conflict, diary, draft,
            Basis(draft) with { Head = new(DiaryId, long.MaxValue, new string('a', 64)) });
    }
}
