using CraftOS.Context;
using CraftOS.HumanResources;
using CraftOS.HumanResources.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public class AbsenceDirectoryTests
{
    private static readonly DateOnly Spring = new(2031, 3, 30);
    private static readonly DateOnly Autumn = new(2031, 10, 26);

    [Theory]
    [InlineData("school", 3, 30, 23)]
    [InlineData("vacation", 10, 26, 25)]
    [InlineData("illness", 1, 3, 24)]
    public void IncludesTheWholeLastDayAndRoundTripsBerlinDates(string kind, int month, int day, int hours)
    {
        var end = new DateOnly(2031, month, day);
        var input = new AbsenceInput(kind, true, end.AddDays(-1), end, null, null);
        var (from, until) = AbsenceRules.Window(input);
        Assert.Equal(TimeSpan.FromHours(24 + hours), until - from);
        Assert.Equal(AbsenceRules.Window(input with { From = end.AddDays(1), Through = end.AddDays(1) }).Start, until);
        Assert.Equal(input, AbsenceRules.Local(kind, true, from, until));
    }

    [Theory]
    [InlineData(3, 30, 60)]
    [InlineData(10, 26, 180)]
    public void ResolvesBothEndpointsOfATimedWindow(int month, int day, int minutes)
    {
        var date = new DateOnly(2031, month, day);
        var input = new AbsenceInput("school", false, date, date, "01:30", "03:30");
        var (from, until) = AbsenceRules.Window(input);
        Assert.Equal(TimeSpan.FromMinutes(minutes), until - from);
        Assert.Equal(input, AbsenceRules.Local("school", false, from, until));
    }

    [Fact]
    public void RejectsUnknownKindsMixedModesAndInvalidOrAmbiguousBoundaries()
    {
        var input = new AbsenceInput("vacation", false, Spring, Spring, "09:00", "10:00");
        foreach (var invalid in new[]
        {
            input with { Kind = "other" }, input with { AllDay = null }, input with { AllDay = true },
            input with { StartAt = null }, input with { EndAt = "09:00" }, input with { EndAt = "07:00" },
            input with { StartAt = "02:30" }, input with { Through = Autumn, EndAt = "02:00" },
            input with { Through = Spring.AddDays(-1) }, input with { Through = DateOnly.MaxValue },
            input with { From = default }, input with { EndAt = "10:00:01" }
        }) Assert.Throws<ModuleException>(() => AbsenceRules.Window(invalid));
    }

    [Fact]
    public void RequiresTheStaffAndAbsenceGrantsTogether()
    {
        static ModuleActor Actor(params string[] permissions) =>
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), false, permissions.ToHashSet());
        const string staff = "personnel.staff.read", write = "personnel.staff.edit";
        const string read = "personnel.absences.read", edit = "personnel.absences.edit";
        Assert.False(EmployeeDirectory.MayReadAbsences(Actor(staff, write)));
        Assert.False(EmployeeDirectory.MayReadAbsences(Actor(read, edit)));
        Assert.True(EmployeeDirectory.MayReadAbsences(Actor(staff, read)));
        Assert.False(EmployeeDirectory.MayEditAbsences(Actor(staff, write, read)));
        Assert.False(EmployeeDirectory.MayEditAbsences(Actor(staff, read, edit)));
        Assert.False(EmployeeDirectory.MayEditAbsences(Actor(staff, write, edit)));
        Assert.True(EmployeeDirectory.MayEditAbsences(Actor(staff, write, read, edit)));
        Assert.True(EmployeeDirectory.MayEditAbsences(new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), true,
            new HashSet<string>())));
    }
}
