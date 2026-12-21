using CraftOS.Context;
using CraftOS.Scheduling;
using CraftOS.Scheduling.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public class CalendarTests
{
    private static readonly AppointmentPlan First = new(" Wartung ", new(2027, 3, 21), "09:00", "Europe/Berlin",
        60, null, Guid.NewGuid(), false, "planned", null);

    [Fact]
    public void WeeklySlotsKeepTheirLocalTimeAcrossTheSpringChange()
    {
        var plans = CalendarRules.Series(new(Guid.NewGuid(), First, 3, 1));
        Assert.Equal("Wartung", plans[0].Title);
        Assert.Equal(new DateOnly(2027, 4, 4), plans[^1].Day);
        var starts = plans.Select(p => CalendarRules.Start(p.Day, p.At, p.Zone)).ToArray();
        Assert.Equal(8, starts[0].Hour);
        Assert.Equal(7, starts[1].Hour);
        Assert.Equal(TimeSpan.FromHours(167), starts[1] - starts[0]);
        Assert.Equal(TimeSpan.FromDays(7), starts[2] - starts[1]);
    }

    [Theory]
    [InlineData(3, 28, "02:30")]
    [InlineData(10, 31, "02:00")]
    [InlineData(5, 1, "24:00")]
    public void NonexistentAmbiguousAndInvalidClocksAreRejected(int month, int day, string at)
    {
        var error = Assert.Throws<ModuleException>(() =>
            CalendarRules.Start(new DateOnly(2027, month, day), at, "Europe/Berlin"));
        Assert.Equal(Failure.Invalid, error.Failure);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(53, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 0)]
    [InlineData(2, 5)]
    public void RecurrenceIsBounded(int count, int weeks) =>
        Assert.Throws<ModuleException>(() => CalendarRules.Series(new(Guid.NewGuid(), First, count, weeks)));

    [Fact]
    public void APrivateSlotCannotNotifyCustomers()
    {
        var plan = First with { Private = true, Channel = new(Guid.NewGuid(), Guid.NewGuid(), 1, true) };
        Assert.Throws<ModuleException>(() => CalendarRules.Validate(plan, true));
    }

    [Fact]
    public void NoticesUseThePublicTemplateAndSkipProvisionalSlots()
    {
        Assert.Null(CalendarRules.Notice(null, "planned"));
        Assert.Equal("confirmation", CalendarRules.Notice("planned", "confirmed"));
        Assert.Equal("change", CalendarRules.Notice("confirmed", "confirmed"));
        Assert.Equal("cancellation", CalendarRules.Notice("confirmed", "cancelled"));
        Assert.Equal("Termin geändert am 21.03.2027 um 09:00 Uhr (Europe/Berlin).", CalendarRules.Message("change", First));
    }

    [Fact]
    public void BoardUsesBerlinTimeWithoutLosingTheOriginalTimeZone()
    {
        var source = First with { Zone = "Europe/London" };
        var site = Guid.NewGuid();
        var input = new MoveAppointment(1, new(2031, 2, 1), "00:20", site, source.EmployeeId);
        var moved = CalendarRules.Move(source, input);
        Assert.Equal("Europe/London", moved.Zone);
        Assert.Equal(new DateOnly(2031, 1, 31), moved.Day);
        Assert.Equal("23:20", moved.At);
        Assert.Equal(site, moved.BranchId);
        Assert.Equal(source.EmployeeId, moved.EmployeeId);
        Assert.Equal(source.Minutes, moved.Minutes);
    }

    [Theory]
    [InlineData(3, 28)]
    [InlineData(10, 31)]
    public void MovingToASkippedOrRepeatedClockTimeIsRejected(int month, int day)
    {
        var input = new MoveAppointment(1, new(2027, month, day), "02:30", null, First.EmployeeId);
        Assert.Throws<ModuleException>(() => CalendarRules.Move(First, input));
    }
}
