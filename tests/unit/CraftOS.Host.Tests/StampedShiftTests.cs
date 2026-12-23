using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public class StampedShiftTests
{
    private static readonly StampScope Scope = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private static readonly Guid Assignment = Guid.NewGuid();
    private static readonly StampConnection Mobile = new(Guid.NewGuid(), StampChannel.Mobile, true,
        [new(Scope, null, true)]);
    private static readonly StampConnection Terminal = new(Guid.NewGuid(), StampChannel.StationaryNfc, true,
        [new(Scope, Assignment, true)]);
    private static readonly DateTimeOffset Morning = new(2027, 1, 4, 8, 0, 0, TimeSpan.FromHours(1));

    private static StampEvent At(StampAction action, DateTimeOffset at, StampConnection source) =>
        new(Guid.NewGuid(), action, at, source.Channel, source.Id);

    private static StampedShift Started() =>
        new StampedShift(Scope).Append(At(StampAction.Start, Morning, Mobile), Mobile);

    [Fact]
    public void MobileStartAndStationaryEndProduceOneUtcShiftWithSeparateBreaks()
    {
        var work = Started();
        var paused = work.Append(At(StampAction.Pause, Morning.AddMinutes(90), Mobile), Mobile);
        var resumed = paused.Append(At(StampAction.Resume, Morning.AddMinutes(105), Mobile), Mobile);
        var end = At(StampAction.End, Morning.AddMinutes(135), Terminal);
        var done = resumed.Append(end, Terminal, Assignment);

        Assert.Equal(StampStatus.Working, work.Status);
        Assert.Equal(StampStatus.Paused, paused.Status);
        Assert.Equal(StampStatus.Working, resumed.Status);
        Assert.Null(resumed.CompletedShift);
        Assert.Null(resumed.Totals);
        Assert.Equal(StampStatus.Completed, done.Status);
        Assert.Equal(Scope, done.Scope);
        Assert.Equal([StampAction.Start, StampAction.Pause, StampAction.Resume, StampAction.End],
            done.Events.Select(e => e.Action));
        Assert.All(done.Events, e => Assert.Equal(TimeSpan.Zero, e.At.Offset));
        Assert.Equal(StampChannel.Mobile, done.Events[0].Channel);
        Assert.Equal(Mobile.Id, done.Events[0].ConnectionId);
        Assert.Equal(end with { At = end.At.ToUniversalTime() }, done.Events[^1]);
        var shift = Assert.IsType<TimeShift>(done.CompletedShift);
        Assert.Equal(Morning, shift.Start);
        Assert.Equal(end.At, shift.End);
        Assert.Equal([TimeKind.Work, TimeKind.Break, TimeKind.Work], shift.Intervals.Select(i => i.Kind));
        Assert.Equal(new TimeTotals(TimeSpan.FromMinutes(120), default, TimeSpan.FromMinutes(15), default),
            done.Totals);
        Assert.Equal(3, resumed.Events.Count);
        Assert.DoesNotContain(Assignment.ToString(), System.Text.Json.JsonSerializer.Serialize(done));
        Assert.DoesNotContain(Assignment.ToString(), Terminal.Assignments[0].ToString());
    }

    [Theory]
    [InlineData(3, 28, 1, 1, 3, 2)]
    [InlineData(10, 31, 2, 2, 2, 1)]
    public void BerlinClockChangeIsExactlyAnHour(int month, int day, int from, int offset, int to, int next)
    {
        var start = new DateTimeOffset(2027, month, day, from, 30, 0, TimeSpan.FromHours(offset));
        var end = new DateTimeOffset(2027, month, day, to, 30, 0, TimeSpan.FromHours(next));
        var done = new StampedShift(Scope).Append(At(StampAction.Start, start, Terminal), Terminal, Assignment)
            .Append(At(StampAction.End, end, Mobile), Mobile);
        Assert.Equal(TimeSpan.FromHours(1), done.Totals?.Work);
    }

    [Fact]
    public void OneTickBeforeLocalMidnightAndTrailingBreakKeepExactBoundaries()
    {
        var midnight = new DateTimeOffset(2027, 1, 5, 0, 0, 0, TimeSpan.FromHours(1));
        var done = new StampedShift(Scope)
            .Append(At(StampAction.Start, midnight.AddTicks(-1), Mobile), Mobile)
            .Append(At(StampAction.Pause, midnight, Mobile), Mobile)
            .Append(At(StampAction.End, midnight.AddTicks(1), Terminal), Terminal, Assignment);
        Assert.Equal(TimeSpan.FromTicks(1), done.Totals?.Work);
        Assert.Equal(TimeSpan.FromTicks(1), done.Totals?.Break);
        Assert.Equal(midnight.UtcTicks, done.Events[1].At.UtcTicks);
    }

    [Fact]
    public void ReplayEvenAfterCompletionChecksCurrentAssignmentAndExactOriginalContent()
    {
        var working = Started();
        var start = working.Events[0];
        var end = At(StampAction.End, Morning.AddHours(1), Terminal);
        var done = working.Append(end, Terminal, Assignment);
        Assert.Same(done, done.Append(start with { At = Morning }, Mobile));
        Assert.Same(done, done.Append(end, Terminal, Assignment));
        Assert.Throws<InvalidOperationException>(() => done.Append(start with { At = Morning.AddTicks(1) }, Mobile));
        Assert.Throws<InvalidOperationException>(() => done.Append(start with { Action = StampAction.Pause }, Mobile));
        var moved = start with { Channel = Terminal.Channel, ConnectionId = Terminal.Id };
        Assert.Throws<InvalidOperationException>(() => done.Append(moved, Terminal, Assignment));
        var another = Terminal with { Id = Guid.NewGuid() };
        Assert.Throws<InvalidOperationException>(() =>
            done.Append(end with { ConnectionId = another.Id }, another, Assignment));
        var alternative = Guid.NewGuid();
        var updated = Terminal with { Assignments = [new(Scope, alternative, true)] };
        Assert.Throws<InvalidOperationException>(() => done.Append(end, updated, alternative));
        var revoked = Terminal with { Assignments = [new(Scope, Assignment, false)] };
        Assert.Throws<ArgumentException>(() => done.Append(end, revoked, Assignment));
        Assert.Equal(2, done.Events.Count);
        Assert.Equal(TimeSpan.FromHours(1), done.Totals?.Work);
    }

    [Theory]
    [InlineData(0, StampAction.End)]
    [InlineData(0, StampAction.Pause)]
    [InlineData(0, StampAction.Resume)]
    [InlineData(1, StampAction.Start)]
    [InlineData(1, StampAction.Resume)]
    [InlineData(2, StampAction.Start)]
    [InlineData(2, StampAction.Pause)]
    [InlineData(3, StampAction.End)]
    [InlineData(3, StampAction.Start)]
    [InlineData(3, StampAction.Resume)]
    [InlineData(1, (StampAction)0)]
    public void InvalidTransitionDoesNotChangeHistory(int prefix, StampAction attempted)
    {
        var shift = new StampedShift(Scope);
        var actions = new[] { StampAction.Start, StampAction.Pause, StampAction.End };
        for (var i = 0; i < prefix; i++)
            shift = shift.Append(At(actions[i], Morning.AddMinutes(i), Mobile), Mobile);
        Assert.Throws<InvalidOperationException>(() =>
            shift.Append(At(attempted, Morning.AddHours(1), Mobile), Mobile));
        Assert.Equal(prefix, shift.Events.Count);
    }

    [Fact]
    public void MissingOrNonIncreasingInstantsAndEmptyIdsAreInvalid()
    {
        var shift = Started();
        var end = At(StampAction.End, Morning.AddTicks(1), Mobile);
        Assert.Throws<ArgumentException>(() => shift.Append(end with { Id = Guid.Empty }, Mobile));
        foreach (var at in new[] { default, Morning.ToUniversalTime(), Morning.AddTicks(-1) })
            Assert.Throws<ArgumentException>(() => shift.Append(end with { At = at }, Mobile));
        Assert.Single(shift.Events);
    }

    [Fact]
    public void UnknownBlockedAndAmbiguousAssignmentsCannotStamp()
    {
        var shift = Started();
        var end = At(StampAction.End, Morning.AddHours(1), Terminal);
        var other = Scope with { EmployeeId = Guid.NewGuid() };
        foreach (var source in new[]
        {
            Terminal with { Assignments = [] },
            Terminal with { Enabled = false },
            Terminal with { Id = Guid.NewGuid() },
            Terminal with { Channel = StampChannel.Mobile },
            Terminal with { Assignments = [new(Scope, Assignment, false)] },
            Terminal with { Assignments = [new(Scope, Assignment, true), new(other, Assignment, true)] }
        })
        {
            var error = Assert.Throws<ArgumentException>(() => shift.Append(end, source, Assignment));
            Assert.DoesNotContain(Assignment.ToString(), error.Message);
        }
        Assert.Throws<ArgumentException>(() => shift.Append(end, Terminal));
        Assert.Throws<ArgumentException>(() => shift.Append(end, Terminal, Guid.Empty));
        Assert.Throws<ArgumentException>(() => shift.Append(end, Terminal, Guid.NewGuid()));
        var mobile = At(StampAction.End, end.At, Mobile);
        Assert.Throws<ArgumentException>(() => shift.Append(mobile, Mobile, Assignment));
        Assert.Throws<ArgumentException>(() => shift.Append(mobile, Mobile with
            { Assignments = [new(Scope, null, true), new(other, null, true)] }));
        Assert.Equal(StampStatus.Working, shift.Status);
    }

    [Fact]
    public void UnregisteredOrInvalidMobileConnectionsAreRejectedEvenForAReplay()
    {
        var shift = Started();
        var first = shift.Events[0];
        foreach (var source in new[]
        {
            Mobile with { Id = Guid.Empty },
            Mobile with { Channel = (StampChannel)99 },
            Mobile with { Enabled = false },
            Mobile with { Assignments = [] },
            Mobile with { Assignments = [new(Scope, null, false)] }
        })
            Assert.Throws<ArgumentException>(() => shift.Append(first with
                { Channel = source.Channel, ConnectionId = source.Id }, source));
    }

    [Fact]
    public void AllThreeScopeKeysAreRequiredAndMustMatchBothChannels()
    {
        var shift = Started();
        foreach (var missing in new[] { Scope with { TenantId = default }, Scope with { CompanyId = default },
                     Scope with { EmployeeId = default } })
            Assert.Throws<ArgumentException>(() => new StampedShift(missing));
        foreach (var foreign in new[] { Scope with { TenantId = Guid.NewGuid() }, Scope with { CompanyId = Guid.NewGuid() },
                     Scope with { EmployeeId = Guid.NewGuid() } })
        {
            var source = Terminal with { Assignments = [new(foreign, Assignment, true)] };
            Assert.Throws<ArgumentException>(() =>
                shift.Append(At(StampAction.End, Morning.AddHours(1), Terminal), source, Assignment));
            Assert.Throws<ArgumentException>(() => new StampedShift(foreign).Append(shift.Events[0], Mobile));
        }
    }
}
