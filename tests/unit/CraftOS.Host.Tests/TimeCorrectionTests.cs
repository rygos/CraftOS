using System.Text.Json;
using CraftOS.Context;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class TimeCorrectionTests
{
    private static readonly TimesheetKey Key = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private static readonly DateTimeOffset Start = new(2027, 4, 17, 8, 0, 0, TimeSpan.Zero);
    private static RequestCorrection Input(string? reason = "Ende nachgetragen") =>
        new(Guid.NewGuid(), 0, "2027-04-17T09:30:00.0000001Z", reason);

    [Fact]
    public void ChangingTheLastWorkEndKeepsTheOriginalAndItsOtherIntervalsIntact()
    {
        var first = new TimeInterval(TimeKind.Work, Start, Start.AddMinutes(15));
        var last = new TimeInterval(TimeKind.Work, Start.AddMinutes(30), Start.AddHours(2));
        var travel = new TimeInterval(TimeKind.Travel, first.End, last.Start);
        var original = new RecordedShift(Key, Start, last.End, [last, travel, first]);
        var end = Start.AddMinutes(90).AddTicks(1);
        var corrected = CorrectionRules.Apply(original, end.UtcTicks);
        Assert.Equal(last.End, original.End);
        Assert.Equal(last, original.Intervals[0]);
        Assert.Equal(end, corrected.End);
        Assert.Equal([last with { End = end }, travel, first], corrected.Intervals);
        Assert.Equal(TimeSpan.FromMinutes(75).Add(TimeSpan.FromTicks(1)), corrected.Totals.Work);
        Assert.True(AllocationRules.Covered(corrected, last.Start.UtcTicks, end.UtcTicks));
        Assert.False(AllocationRules.Covered(corrected, last.Start.UtcTicks, end.UtcTicks + 1));
    }

    [Theory]
    [InlineData(TimeKind.Break)]
    [InlineData(TimeKind.Travel)]
    public void AdjacentEndIsAllowedButOneTickIntoALaterSectionIsNot(TimeKind kind)
    {
        var original = new RecordedShift(Key, Start, Start.AddHours(3),
            [new(TimeKind.Work, Start, Start.AddHours(1)), new(kind, Start.AddHours(2), Start.AddHours(3))]);
        var boundary = Start.AddHours(2).UtcTicks;
        var change = CorrectionRules.Apply(original, boundary);
        Assert.Equal(original.End, change.End);
        Assert.Equal(TimeSpan.FromHours(2), change.Totals.Work);
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() => CorrectionRules.Apply(original, boundary + 1)).Failure);
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() => CorrectionRules.Apply(original, Start.UtcTicks)).Failure);
    }

    [Fact]
    public void AReservedGapIsKeptAndARecordingWithoutWorkCannotBeCorrected()
    {
        var gap = new RecordedShift(Key, Start, Start.AddHours(2), [new(TimeKind.Work, Start, Start.AddHours(1))]);
        Assert.Equal(gap.End, CorrectionRules.Apply(gap, Start.AddMinutes(45).UtcTicks).End);
        var travel = new RecordedShift(Key, Start, Start.AddHours(1), [new(TimeKind.Travel, Start, Start.AddHours(1))]);
        Assert.Null(CorrectionRules.LastWork(travel));
        Assert.Throws<ModuleException>(() => CorrectionRules.Apply(travel, Start.AddMinutes(1).UtcTicks));
    }

    [Theory]
    [InlineData("2027-10-31T02:30:00+02:00", "2027-10-31T02:30:00+01:00", 36000000000L)]
    [InlineData("2027-03-28T01:30:00+01:00", "2027-03-28T03:30:00+02:00", 36000000000L)]
    [InlineData("2027-04-17T23:59:59.9999999+02:00", "2027-04-18T00:00:00+02:00", 1L)]
    public void ExactInstantsAcrossBerlinMidnightAndClockChanges(string from, string to, long ticks)
    {
        var begin = OwnTimeRules.Instant(from);
        var shift = new RecordedShift(Key, begin, begin.AddHours(2), [new(TimeKind.Work, begin, begin.AddHours(2))]);
        var input = CorrectionRules.Validate(Input() with { End = to });
        Assert.Equal(ticks, CorrectionRules.Apply(shift, input.End).Totals.Work.Ticks);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Erfassung\nprüfen")]
    public void AReasonWithoutControlCharactersIsRequired(string? text) =>
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() => CorrectionRules.Validate(Input(text))).Failure);

    [Fact]
    public void RequiresExactEndVersionRequestIdAndBoundedReason()
    {
        Assert.Equal(new string('x', 240), CorrectionRules.Validate(Input("  " + new string('x', 240))).Reason);
        foreach (var invalid in new[] { Input(new string('x', 241)), Input() with { BaseVersion = -1 },
            Input() with { RequestId = Guid.Empty }, Input() with { End = "2027-04-17T09:30:00" },
            Input() with { End = "2027-04-17T09:30:00.00000001Z" } })
            Assert.Throws<ModuleException>(() => CorrectionRules.Validate(invalid));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DecideCorrection>("{}", JsonSerializerOptions.Web));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<RequestCorrection>("{}", JsonSerializerOptions.Web));
    }

    [Fact]
    public void ApplicationAndDecisionAreSeparateAndEvenOwnersCannotApproveTheirOwnRequest()
    {
        ModuleActor Actor(bool owner, params string[] grants) =>
            new(Key.TenantId, Guid.NewGuid(), Guid.NewGuid(), owner, grants.ToHashSet(StringComparer.Ordinal));
        var own = Actor(false, "timetracking.self.read", "timetracking.self.write", "timetracking.self.correct");
        Assert.True(CorrectionRules.Own(own, true));
        Assert.False(CorrectionRules.Review(own, false));
        var review = Actor(false, "timetracking.self.read", "timetracking.corrections.read");
        Assert.True(CorrectionRules.Review(review, false));
        Assert.False(CorrectionRules.Review(review, true));
        Assert.False(CorrectionRules.Own(review, false));
        var owner = Actor(true);
        var record = new Correction(Key.TenantId, Key.CompanyId, Key.EmployeeId, Key.Id, Guid.NewGuid(),
            Guid.NewGuid(), owner.UserId, owner.MembershipId, Guid.NewGuid(), Start.UtcDateTime, 1, 0,
            Start.UtcTicks, Start.AddHours(2).UtcTicks, Start.AddHours(1).UtcTicks, Start.AddHours(1).UtcTicks, "Test");
        Assert.False(CorrectionRules.Other(owner, Guid.NewGuid(), record));
        Assert.False(CorrectionRules.Other(review, Key.EmployeeId, record));
        Assert.False(CorrectionRules.Other(review, Guid.NewGuid(), record with { MembershipId = review.MembershipId }));
        Assert.True(CorrectionRules.Other(review, Guid.NewGuid(), record));
    }
}
