using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class TimeTrackingPersistenceTests
{
    private static readonly TimesheetKey Key = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private static readonly DateTimeOffset Start = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(1);
    private static readonly TimeInterval Work = new(TimeKind.Work, Start, End);

    [Fact]
    public void AllPartsOfTheKeyAreRequired()
    {
        foreach (var key in new[] { Key with { TenantId = Guid.Empty }, Key with { CompanyId = Guid.Empty },
                     Key with { EmployeeId = Guid.Empty }, Key with { Id = Guid.Empty } })
            Assert.Throws<ArgumentException>(() => new RecordedShift(key, Start, End, [Work]));
    }

    [Fact]
    public void EmptyAndUnsupportedEntriesAreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => new RecordedShift(Key, Start, End, null!));
        Assert.Throws<ArgumentException>(() => new RecordedShift(Key, Start, End, []));
        foreach (var kind in new[] { TimeKind.Order, (TimeKind)0 })
            Assert.Throws<ArgumentException>(() => new RecordedShift(Key, Start, End, [Work with { Kind = kind }]));
    }

    [Fact]
    public void TheWholeShiftMustPassDomainValidation()
    {
        Assert.Throws<ArgumentException>(() => new RecordedShift(Key, End, Start, [Work]));
        Assert.Throws<ArgumentException>(() => new RecordedShift(Key, Start, End, [Work with { End = End.AddTicks(1) }]));
        Assert.Throws<ArgumentException>(() => new RecordedShift(Key, Start, End, [Work with { End = Start }]));
        Assert.Throws<ArgumentException>(() => new RecordedShift(Key, Start, End,
            [Work, new(TimeKind.Break, End.AddTicks(-1), End)]));
    }

    [Fact]
    public void SubsequentInputChangesCannotAlterTheValidatedShift()
    {
        TimeInterval[] entries = [Work];
        var shift = new RecordedShift(Key, Start, End, entries);
        entries[0] = Work with { End = Start };
        Assert.Equal(Work, Assert.Single(shift.Intervals));
        Assert.Equal(End - Start, shift.Totals.Work);
    }
}
