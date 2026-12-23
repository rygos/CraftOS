using System.Text.Json;
using CraftOS.TimeTracking;
using CraftOS.TimeTracking.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PersonalOnlineStampPlanTests
{
    private static readonly OnlineStampAuthority Current = new(
        new(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()), Guid.NewGuid()),
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 3);
    private static readonly Guid CaseId = Guid.NewGuid();
    private static readonly DateTimeOffset At = new(2026, 12, 31, 23, 0, 0, TimeSpan.Zero);

    private static PostPersonalOnlineStamp Request(string action) =>
        new(CaseId, Guid.NewGuid(), action, Current.DeviceId, Current.DeviceRevision);

    private static OnlineStampCase Case(params OnlineStampEntry[] rows) =>
        new(CaseId, Current.Workplace, Current.UserId, Current.MembershipId, false, rows);

    private static OnlineStampDecision Decide(PostPersonalOnlineStamp request, OnlineStampCase? row = null,
        OnlineStampEntry? previous = null, OnlineStampAuthority? authority = null,
        bool another = false, DateTimeOffset? at = null) =>
        PersonalOnlineStampPlan.Decide(request, authority ?? Current, row, previous, another, () => at ?? At);

    [Fact]
    public void FreshActionsUseExactServerTicksAndNoCompletedShift()
    {
        var start = Decide(Request("start"));
        var pause = Decide(Request("pause"), Case(start.Entry), at: At.AddTicks(1));
        var resume = Decide(Request("resume"), Case(start.Entry, pause.Entry), at: At.AddTicks(2));
        Assert.True(start.Receipt.Created);
        Assert.Equal(At, start.Receipt.At);
        Assert.Equal(At.AddTicks(1), pause.Receipt.At);
        Assert.Equal(At.AddTicks(2), resume.Receipt.At);
        Assert.Equal(StampChannel.Mobile, resume.Entry.Event.Channel);
        Assert.Equal(Current.DeviceId, resume.Entry.Event.ConnectionId);
        Assert.Equal(Current.SessionId, resume.Entry.Source.SessionId);
        Assert.Equal(Current.DeviceRevision, resume.Entry.Source.DeviceRevision);
        Assert.Throws<ArgumentException>(() => Decide(Request("end"), Case(start.Entry)));
    }

    [Fact]
    public void ResponseLossReturnsOriginalEventWithoutReadingClock()
    {
        var request = Request("start");
        var first = Decide(request);
        var replay = PersonalOnlineStampPlan.Decide(request, Current, Case(first.Entry), first.Entry,
            false, () => throw new InvalidOperationException("Clock must not run"));
        Assert.False(replay.Created);
        Assert.Equal(first.Entry, replay.Entry);
        Assert.Equal(first.Receipt with { Created = false }, replay.Receipt);
        Assert.Throws<InvalidOperationException>(() => Decide(request with { Action = "pause" },
            Case(first.Entry), first.Entry));
        Assert.Throws<InvalidOperationException>(() => Decide(request with { CaseId = Guid.NewGuid() },
            Case(first.Entry), first.Entry));
        Assert.Throws<InvalidOperationException>(() => Decide(request, Case(first.Entry), first.Entry,
            Current with { SessionId = Guid.NewGuid() }));
        Assert.Throws<InvalidOperationException>(() => Decide(request with { DeviceRevision = 4 },
            Case(first.Entry), first.Entry, Current with { DeviceRevision = 4 }));
        Assert.Throws<InvalidOperationException>(() => Decide(request, Case(first.Entry), first.Entry,
            Current with { Workplace = Current.Workplace with { BranchId = Guid.NewGuid() } }));
        Assert.Throws<InvalidOperationException>(() => Decide(request, Case(first.Entry), first.Entry,
            Current with { MembershipId = Guid.NewGuid() }));
    }

    [Fact]
    public void InvalidTransitionsAndInexactClockNeverReadOrInventTimes()
    {
        var first = Decide(Request("start"));
        var row = Case(first.Entry);
        Assert.Throws<InvalidOperationException>(() => Decide(Request("pause")));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("resume"), row));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("start"), row));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("start"), another: true));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("pause"), row));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("pause"), row, at: At.AddTicks(-1)));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("pause"), row, at: At.AddTicks(1).ToOffset(TimeSpan.FromHours(1))));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("pause"), row with { Resolved = true }, at: At.AddTicks(1)));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("pause") with { EventId = first.Entry.Event.Id },
            row, at: At.AddTicks(1)));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("pause"), Case(first.Entry with
        { Event = first.Entry.Event with { Channel = StampChannel.StationaryNfc } }), at: At.AddTicks(1)));
    }

    [Fact]
    public void DeviceAndWorkplaceMustMatchAndFreshRevisionDoesNotRewriteHistory()
    {
        var first = Decide(Request("start"));
        var next = Current with { DeviceRevision = 4, SessionId = Guid.NewGuid() };
        var pause = Decide(Request("pause") with { DeviceRevision = 4 }, Case(first.Entry),
            authority: next, at: At.AddTicks(1));
        Assert.Equal(next, pause.Entry.Source);
        Assert.Equal(Current, first.Entry.Source);
        Assert.Throws<ArgumentException>(() => Decide(Request("start") with { DeviceRevision = 2 }));
        Assert.Throws<ArgumentException>(() => Decide(Request("start") with { DeviceId = Guid.NewGuid() }));
        Assert.Throws<ArgumentException>(() => Decide(Request("start"), authority: Current with { SessionId = Guid.Empty }));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("pause"), Case(first.Entry),
            authority: Current with { Workplace = Current.Workplace with { BranchId = Guid.NewGuid() } },
            at: At.AddTicks(1)));
        var foreign = Current with { DeviceId = Guid.NewGuid() };
        Assert.Throws<InvalidOperationException>(() => Decide(Request("pause") with { DeviceId = foreign.DeviceId },
            Case(first.Entry), authority: foreign, at: At.AddTicks(1)));
    }

    [Fact]
    public void RevisionHistoryAndReplayRejectContradictoryOrStaleEvidence()
    {
        var request = Request("start");
        var first = Decide(request);
        var next = Current with { DeviceRevision = 4, SessionId = Guid.NewGuid() };
        var pause = Decide(Request("pause") with { DeviceRevision = 4 }, Case(first.Entry),
            authority: next, at: At.AddTicks(1));
        var row = Case(first.Entry, pause.Entry);
        Assert.Throws<InvalidOperationException>(() => Decide(Request("resume"), row, at: At.AddTicks(2)));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("pause"), Case(first.Entry),
            authority: Current with { SessionId = Guid.NewGuid() }, at: At.AddTicks(1)));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("pause") with { DeviceRevision = 4 },
            Case(first.Entry), authority: Current with { DeviceRevision = 4 }, at: At.AddTicks(1)));
        Assert.Throws<InvalidOperationException>(() => Decide(request, row, first.Entry));
        Assert.Throws<InvalidOperationException>(() => Decide(request, Case(first.Entry, first.Entry), first.Entry));
        Assert.Throws<InvalidOperationException>(() => Decide(request, Case(pause.Entry, first.Entry), first.Entry));
        var wrongDevice = pause.Entry with
        { Source = next with { DeviceId = Guid.NewGuid() } };
        Assert.Throws<InvalidOperationException>(() => Decide(request, Case(first.Entry, wrongDevice), first.Entry));
        Assert.Throws<InvalidOperationException>(() => Decide(Request("resume") with { DeviceRevision = 5 },
            row, authority: Current with { DeviceRevision = 5 }, at: At.AddTicks(2)));
        var resolved = Case(first.Entry) with { Resolved = true };
        Assert.False(Decide(request, resolved, first.Entry).Created);
    }

    [Fact]
    public void TypedInputDoesNotAcceptClientTimeOrLocationOrActor()
    {
        var request = Request("start");
        var json = JsonSerializer.Serialize(request);
        foreach (var field in new[] { "at", "location", "employeeId", "actorId", "sessionId", "cardAssignmentId" })
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PostPersonalOnlineStamp>(
                json[..^1] + ",\"" + field + "\":null}"));
        Assert.Throws<ArgumentException>(() => Decide(request with { Action = "Start" }));
        Assert.Throws<ArgumentException>(() => Decide(request with { Action = null }));
    }
}
