using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PendingStampJournalBoundsTests
{
    private static readonly DateTimeOffset Midnight = new(2027, 1, 1, 0, 0, 0, TimeSpan.FromHours(1));
    private static readonly Guid Source = Guid.NewGuid();
    private static StampEvent At(StampAction action, DateTimeOffset time) =>
        new(Guid.NewGuid(), action, time, StampChannel.Mobile, Source);

    [Fact]
    public void UnknownStartDoesNotInventLowerBoundAndMidnightEndIsExclusive()
    {
        Assert.Equal((0L, Midnight.UtcTicks),
            PendingStampJournal.PendingBounds([At(StampAction.End, Midnight)]));
    }

    [Fact]
    public void UnknownEndDoesNotInventUpperBound()
    {
        var start = Midnight.AddTicks(-1);
        Assert.Equal((start.UtcTicks, DateTimeOffset.MaxValue.UtcTicks),
            PendingStampJournal.PendingBounds([At(StampAction.Start, start)]));
    }

    [Fact]
    public void CompleteButOutOfOrderEvidenceUsesExactHalfOpenRange()
    {
        var start = Midnight.AddTicks(-1);
        var end = Midnight.AddTicks(1);
        Assert.Equal((start.UtcTicks, end.UtcTicks),
            PendingStampJournal.PendingBounds([At(StampAction.End, end), At(StampAction.Start, start)]));
    }

    [Fact]
    public void ContradictoryOrDuplicateBoundsKeepConservativeGuard()
    {
        var full = (0L, DateTimeOffset.MaxValue.UtcTicks);
        Assert.Equal(full, PendingStampJournal.PendingBounds([At(StampAction.End, Midnight),
            At(StampAction.Start, Midnight.AddTicks(1))]));
        Assert.Equal(full, PendingStampJournal.PendingBounds([At(StampAction.Start, Midnight),
            At(StampAction.Start, Midnight.AddTicks(-1))]));
        Assert.Equal(full, PendingStampJournal.PendingBounds([At(StampAction.End, Midnight),
            At(StampAction.Resume, Midnight.AddTicks(1))]));
    }
}
