using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PendingStampedShiftTests
{
    private static readonly StampScope Person = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private static readonly StampWorkplace Workplace = new(Person, Guid.NewGuid());
    private static readonly Guid Card = Guid.NewGuid();
    private static readonly StampConnection Mobile = new(Guid.NewGuid(), StampChannel.Mobile, true, [new(Person, null, true)]);
    private static readonly StampConnection Terminal = new(Guid.NewGuid(), StampChannel.StationaryNfc, true, [new(Person, Card, true)]);
    private static readonly DateOnly December = new(2026, 12, 1);
    private static readonly DateOnly January = new(2027, 1, 1);
    private static readonly DateTimeOffset Midnight = new(2027, 1, 1, 0, 0, 0, TimeSpan.FromHours(1));
    private static readonly HashSet<DateOnly> None = [];

    private static StampEvent At(StampAction action, DateTimeOffset at, StampConnection source) =>
        new(Guid.NewGuid(), action, at, source.Channel, source.Id);

    [Fact]
    public void EndFirstAtMidnightNeverInventsWorkAndRequiresCompleteManifest()
    {
        var start = At(StampAction.Start, Midnight.AddMinutes(-135), Mobile);
        var pause = At(StampAction.Pause, Midnight.AddMinutes(-45), Mobile);
        var resume = At(StampAction.Resume, Midnight.AddMinutes(-30), Mobile);
        var end = At(StampAction.End, Midnight, Terminal);
        Guid[] manifest = [start.Id, pause.Id, resume.Id, end.Id];
        var first = new PendingStampedShift(Workplace).Admit(Workplace, end, Terminal, Card);
        Assert.True(first.BlocksMonth(December));
        Assert.False(first.BlocksMonth(January));
        Assert.Throws<InvalidOperationException>(() => first.Reconcile(Workplace, manifest, None));
        var endpoints = first.Admit(Workplace, start, Mobile);
        Assert.Throws<InvalidOperationException>(() => endpoints.Reconcile(Workplace, manifest, None));
        var pending = endpoints.Admit(Workplace, resume, Mobile).Admit(Workplace, pause, Mobile);
        var result = pending.Reconcile(Workplace, manifest, None);
        Assert.Equal(new TimeTotals(TimeSpan.FromMinutes(120), default, TimeSpan.FromMinutes(15), default), result.Month(December));
        Assert.Equal(default(TimeTotals), result.Month(January));
        Assert.Equal(start.At, result.Shift.Start);
        Assert.Equal(end.At, result.Shift.End);
        Assert.Equal(4, pending.Events.Count);
        Assert.Single(first.Events);
        Assert.True(pending.BlocksMonth(December)); // no persistence merely by reconciliation
        Assert.Throws<InvalidOperationException>(() => pending.Reconcile(Workplace, manifest, new HashSet<DateOnly> { December }));
        Assert.Equal(result.Month(December), pending.Reconcile(Workplace, manifest, new HashSet<DateOnly> { January }).Month(December));
        Assert.Throws<InvalidOperationException>(() => pending.Reconcile(Workplace, [end.Id, resume.Id, pause.Id, start.Id], None));
    }

    [Fact]
    public void ExactTicksAcrossMonthAndDayBoundaryAreNotRoundedOrDoubleCounted()
    {
        var start = At(StampAction.Start, Midnight.AddTicks(-1), Mobile);
        var pause = At(StampAction.Pause, Midnight, Mobile);
        var end = At(StampAction.End, Midnight.AddTicks(1), Terminal);
        var pending = new PendingStampedShift(Workplace).Admit(Workplace, end, Terminal, Card)
            .Admit(Workplace, pause, Mobile).Admit(Workplace, start, Mobile);
        var result = pending.Reconcile(Workplace, [start.Id, pause.Id, end.Id], None);
        Assert.Equal(new TimeTotals(TimeSpan.FromTicks(1), default, default, default), result.Month(December));
        Assert.Equal(new TimeTotals(default, default, TimeSpan.FromTicks(1), default), result.Month(January));
        Assert.Throws<InvalidOperationException>(() => pending.Reconcile(Workplace, [start.Id, pause.Id, end.Id], new HashSet<DateOnly> { January }));
        Assert.Throws<InvalidOperationException>(() => pending.Reconcile(Workplace, [start.Id, pause.Id, end.Id], new HashSet<DateOnly> { December }));
    }

    [Fact]
    public void AdmissionRechecksCardAndBranchEvenForReplayAndWithdrawalKeepsHistory()
    {
        var end = At(StampAction.End, Midnight, Terminal);
        var pending = new PendingStampedShift(Workplace).Admit(Workplace, end, Terminal, Card);
        Assert.Same(pending, pending.Admit(Workplace, end with { At = end.At.ToUniversalTime() }, Terminal, Card));
        Assert.Throws<ArgumentException>(() => pending.Admit(Workplace, end, Terminal with { Assignments = [new(Person, Card, false)] }, Card));
        Assert.Throws<ArgumentException>(() => pending.Admit(Workplace, end, Terminal with { Assignments = [new(Person, Card, true), new(Person, Card, true)] }, Card));
        Assert.Throws<InvalidOperationException>(() => pending.Admit(Workplace, end with { At = end.At.AddTicks(-1) }, Terminal, Card));
        var foreign = Workplace with { BranchId = Guid.NewGuid() };
        Assert.Throws<InvalidOperationException>(() => pending.Admit(foreign, end, Terminal, Card));
        Assert.Throws<InvalidOperationException>(() => pending.Withdraw(foreign));
        Assert.Throws<InvalidOperationException>(() => pending.Reconcile(foreign, [end.Id], None));
        var withdrawn = pending.Withdraw(Workplace);
        Assert.True(withdrawn.Withdrawn);
        Assert.Single(withdrawn.Events);
        Assert.False(withdrawn.BlocksMonth(December));
        Assert.Same(withdrawn, withdrawn.Withdraw(Workplace));
        Assert.Throws<InvalidOperationException>(() => withdrawn.Admit(Workplace, end, Terminal, Card));
        Assert.Throws<InvalidOperationException>(() => withdrawn.Reconcile(Workplace, [end.Id], None));
        Assert.DoesNotContain(Card.ToString(), System.Text.Json.JsonSerializer.Serialize(pending));
    }

    [Fact]
    public void InvalidTimelineRemainsPendingAndCannotBecomeAnInterval()
    {
        var end = At(StampAction.End, Midnight, Terminal);
        var start = At(StampAction.Start, Midnight.AddMinutes(-30), Mobile);
        var resume = At(StampAction.Resume, Midnight.AddMinutes(-15), Mobile);
        var pending = new PendingStampedShift(Workplace).Admit(Workplace, end, Terminal, Card)
            .Admit(Workplace, start, Mobile).Admit(Workplace, resume, Mobile);
        Assert.Throws<InvalidOperationException>(() => pending.Reconcile(Workplace, [start.Id, resume.Id, end.Id], None));
        Assert.True(pending.BlocksMonth(December));
        Assert.False(pending.BlocksMonth(January));
        var secondEnd = At(StampAction.End, Midnight.AddTicks(1), Terminal);
        var ambiguous = pending.Admit(Workplace, secondEnd, Terminal, Card);
        Assert.True(ambiguous.BlocksMonth(January));
        Assert.Throws<InvalidOperationException>(() => ambiguous.Reconcile(Workplace, [start.Id, resume.Id, end.Id, secondEnd.Id], None));
    }

    [Fact]
    public void MissingEndCannotAssertAnEmptyMonthAndWrongPersonIsRejected()
    {
        var start = At(StampAction.Start, Midnight.AddTicks(-1), Mobile);
        var pending = new PendingStampedShift(Workplace).Admit(Workplace, start, Mobile);
        Assert.True(pending.BlocksMonth(December));
        Assert.True(pending.BlocksMonth(January));
        Assert.False(pending.BlocksMonth(December.AddMonths(-1)));
        var end = At(StampAction.End, Midnight, Terminal);
        Assert.Throws<ArgumentException>(() => pending.Admit(Workplace, end, Terminal with
        { Assignments = [new(Person with { EmployeeId = Guid.NewGuid() }, Card, true)] }, Card));
    }
}
