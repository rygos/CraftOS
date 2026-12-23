using System.Text.Json;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class WarningBasisTests
{
    private static readonly DateOnly Day = new(2027, 1, 5);
    private static readonly DateTimeOffset Start = new(2027, 1, 5, 6, 0, 0, TimeSpan.Zero);
    private readonly TimesheetKey key = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private readonly AssignedWorkModel model = new(Guid.NewGuid(), 2, Day, null, Guid.NewGuid(), 4,
        "Testwoche", 110, true, true, false, 110, 600);

    private static VersionedShift Work(TimesheetKey key, DateTimeOffset start, DateTimeOffset end)
    {
        var shift = new RecordedShift(key, start, end, [new(TimeKind.Work, start, end)]);
        return new(shift, shift, 0);
    }

    private static WorkDayEvaluation DayOf(DateOnly date, AssignedWorkModel[] models, VersionedShift[] shifts,
        PreviousEnd? previous = null) => OwnWorkDay.Project(date, models, shifts, previous, DateTime.UnixEpoch);

    [Fact]
    public void SameWholeShiftHasTheSameSourcesFromBothDaysAndEitherPredecessorQuery()
    {
        var before = Day.AddDays(-1);
        var midnight = WorkingTimeDay.Window(Day).Start;
        var start = midnight.AddMinutes(-110);
        var shift = Work(key, start, midnight.AddTicks(1));
        var prior = Work(key with { Id = Guid.NewGuid() }, start.AddHours(-2), start.AddHours(-1));
        var first = model with { From = before, UntilExclusive = Day, AssignmentId = Guid.NewGuid(),
            AssignmentRevision = 1, ModelRevision = 3, TargetMinutes = 90 };
        var left = DayOf(before, [model, first], [shift, prior]);
        var right = DayOf(Day, [first, model], [shift], new(prior.Reference, prior.Effective.End));
        Assert.Equal("1", right.View.TotalsTicks.Work);
        Assert.Equal(2, left.Warnings.Count);
        Assert.Equal(left.Warnings, right.Warnings);
        Assert.Equal(2, left.Warnings.Concat(right.Warnings).Distinct().Count());
        foreach (var warning in right.Warnings)
        {
            Assert.Equal(shift.Reference, warning.Current);
            Assert.Equal(new WarningModel(first.AssignmentId, 1, first.ModelId, 3), warning.Models[0]);
            Assert.Equal(new WarningModel(model.AssignmentId, 2, model.ModelId, 4), warning.Models[1]);
        }
        Assert.Equal(prior.Reference, right.Warnings[0].Previous);
        Assert.Null(right.Warnings[1].Previous);
        Assert.Equal(TimeSpan.FromMinutes(110).Ticks + 1, right.Warnings[1].Warning.Actual.Ticks);
        Assert.Equal(midnight.UtcTicks + 1, right.Warnings[1].Warning.EndUtc.UtcTicks);
        Assert.DoesNotContain(prior.Effective.Key.Id.ToString(), JsonSerializer.Serialize(right.View));
        var atMidnight = Work(key, start.AddTicks(-1), midnight);
        var only = Assert.Single(DayOf(before, [first, model], [atMidnight]).Warnings);
        Assert.Equal(first.AssignmentId, Assert.Single(only.Models).AssignmentId);
        foreach (var revision in new[] { first with { ModelRevision = 5 }, first with { AssignmentRevision = 2 } })
        {
            var changed = DayOf(Day, [revision, model], [shift], new(prior.Reference, prior.Effective.End));
            Assert.Equal(right.Warnings[1].Warning, changed.Warnings[1].Warning);
            Assert.NotEqual(right.Warnings[1], changed.Warnings[1]);
        }
    }

    [Fact]
    public void OnlyRestDependsOnTheImmediatePredecessorEvenWhenTheDurationIsUnchanged()
    {
        var shift = Work(key, Start, Start.AddHours(2));
        var previous = new PreviousEnd(new(key with { Id = Guid.NewGuid() }, 0, null), Start.AddHours(-8));
        var report = DayOf(Day, [model], [shift], previous);
        var rest = report.Warnings[0];
        var maximum = report.Warnings[1];
        Assert.Equal(TimeWarningKind.MinimumRest, rest.Warning.Kind);
        Assert.Equal(TimeWarningKind.MaximumPerShift, maximum.Warning.Kind);
        Assert.Equal(maximum, Assert.Single(DayOf(Day, [model], [shift]).Warnings));
        foreach (var changed in new[] { previous.Shift with { Version = 1, CorrectionId = Guid.NewGuid() },
                     previous.Shift with { Key = key with { Id = Guid.NewGuid() } } })
        {
            var warnings = DayOf(Day, [model], [shift], previous with { Shift = changed }).Warnings;
            Assert.Equal(rest.Warning, warnings[0].Warning);
            Assert.NotEqual(rest, warnings[0]);
            Assert.Equal(maximum, warnings[1]);
        }
        var corrected = shift with { Effective = CorrectionRules.Apply(shift.Original, shift.Effective.End.UtcTicks - 1),
            Version = 1, CorrectionId = Guid.NewGuid() };
        var next = DayOf(Day, [model], [corrected], previous);
        Assert.Equal(rest.Warning, next.Warnings[0].Warning);
        Assert.All(next.Warnings, w => Assert.Equal(corrected.Reference, w.Current));
        Assert.NotEqual(rest, next.Warnings[0]);
        Assert.NotEqual(maximum, next.Warnings[1]);
    }

    [Fact]
    public void ScopeIsPartOfIdentityButDisplayClockOtherShiftsAndUnrelatedRevisionsAreNot()
    {
        var shift = Work(key, Start, Start.AddHours(2));
        var first = Assert.Single(DayOf(Day, [model], [shift]).Warnings);
        var unrelated = model with { AssignmentId = Guid.NewGuid(), From = Day.AddDays(1), ModelRevision = 30 };
        var later = Work(key with { Id = Guid.NewGuid() }, Start.AddHours(2), Start.AddHours(3));
        var again = OwnWorkDay.Project(Day, [unrelated, model with { Name = "Neue Anzeige", TargetMinutes = 60 }],
            [later, shift], null, DateTime.UnixEpoch.AddYears(1));
        Assert.Equal(first, again.Warnings[0]);
        Assert.Equal(TimeSpan.Zero, again.Warnings[1].Warning.Actual);
        Assert.Equal(shift.Reference, again.Warnings[1].Previous);
        foreach (var other in new[] { key with { TenantId = Guid.NewGuid() }, key with { CompanyId = Guid.NewGuid() },
                     key with { EmployeeId = Guid.NewGuid() } })
        {
            var separate = Work(other, Start, shift.Effective.End);
            Assert.NotEqual(first, Assert.Single(DayOf(Day, [model], [separate]).Warnings));
            var foreign = new PreviousEnd(new(other with { Id = Guid.NewGuid() }, 0, null), Start.AddHours(-8));
            Assert.Throws<InvalidOperationException>(() => DayOf(Day, [model], [shift], foreign));
        }
    }

    [Theory]
    [InlineData(3, 28, 1, 2)]
    [InlineData(10, 31, 2, 1)]
    public void BothBerlinClockChangesKeepAbsoluteTicks(int month, int day, int from, int until)
    {
        var date = new DateOnly(2027, month, day);
        var start = new DateTimeOffset(2027, month, day, 0, 30, 0, TimeSpan.Zero);
        var end = start.AddHours(1).AddTicks(1);
        var shift = Work(key, start.ToOffset(TimeSpan.FromHours(from)), end.ToOffset(TimeSpan.FromHours(until)));
        var rules = model with { MaximumShiftMinutes = 60 };
        var basis = Assert.Single(DayOf(date, [rules], [shift]).Warnings);
        Assert.Equal(new TimeWarning(TimeWarningKind.MaximumPerShift, start, end, end - start, TimeSpan.FromHours(1)),
            basis.Warning);
        Assert.Equal(basis, Assert.Single(DayOf(date, [rules], [Work(key, start, end)]).Warnings));
        Assert.Empty(DayOf(date, [rules], [Work(key, start, end.AddTicks(-1))]).Warnings);
    }

    [Fact]
    public void NoBasisForGapsInModelCoverageAmbiguousRulesOrEmptyDays()
    {
        var midnight = WorkingTimeDay.Window(Day).Start;
        var shift = Work(key, midnight.AddHours(-2), midnight.AddTicks(1));
        var before = model with { AssignmentId = Guid.NewGuid(), From = Day.AddDays(-1), UntilExclusive = Day };
        Assert.Empty(DayOf(Day, [model], []).Warnings);
        foreach (var input in new AssignedWorkModel[][] { [], [model], [before, model, model],
                     [before, model with { MinimumRestMinutes = 599 }] })
        {
            var day = DayOf(Day, input, [shift]);
            Assert.False(Assert.Single(day.View.Shifts).RulesClear);
            Assert.Empty(day.Warnings);
        }
    }
}
