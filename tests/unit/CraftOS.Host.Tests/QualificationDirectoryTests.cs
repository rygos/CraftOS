using CraftOS.Context;
using CraftOS.HumanResources;
using Xunit;

namespace CraftOS.Host.Tests;

public class QualificationDirectoryTests
{
    private static readonly Guid Kind = Guid.NewGuid();

    [Theory]
    [InlineData(3, 30, 23, 23, 22)]
    [InlineData(10, 26, 25, 22, 23)]
    [InlineData(1, 15, 24, 23, 23)]
    public void CountsTheEntireBerlinDayIncludingClockChanges(int month, int day, int hours, int startHour, int endHour)
    {
        var date = new DateOnly(2031, month, day);
        var window = QualificationValidity.Window(Kind, date, date);
        var midnight = new DateTimeOffset(2031, month, day, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal(midnight.AddDays(-1).AddHours(startHour), window.ValidFrom);
        Assert.Equal(midnight.AddHours(endHour), window.ValidUntilExclusive);
        Assert.Equal(TimeSpan.FromHours(hours), window.ValidUntilExclusive - window.ValidFrom);
        Assert.True(QualificationValidity.Covers(Kind, window.ValidFrom, window.ValidUntilExclusive, [window]));
        Assert.False(QualificationValidity.Covers(Kind, window.ValidFrom, window.ValidUntilExclusive.AddTicks(1), [window]));
    }

    [Fact]
    public void RejectsInvalidDatesBeforeAdvancingTheLastDay()
    {
        var day = new DateOnly(2031, 1, 1);
        Assert.Throws<ModuleException>(() => QualificationValidity.Window(Kind, day, day.AddDays(-1)));
        Assert.Throws<ModuleException>(() => QualificationValidity.Window(Kind, day, DateOnly.MaxValue));
        Assert.Throws<ModuleException>(() => QualificationValidity.Window(Kind, default, day));
    }

    [Fact]
    public void PersonnelGrantsAreIndependentAndRequireExistingStaffRights()
    {
        static ModuleActor Actor(params string[] permissions) =>
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), false, permissions.ToHashSet());
        const string staff = "personnel.staff.read", write = "personnel.staff.edit";
        const string read = "personnel.qualifications.read", edit = "personnel.qualifications.edit";
        const string manage = "personnel.qualifications.manage";
        Assert.False(EmployeeDirectory.MayReadQualifications(Actor(staff, write)));
        Assert.False(EmployeeDirectory.MayReadQualifications(Actor(read)));
        Assert.False(EmployeeDirectory.MayEditQualifications(Actor(staff, read, edit)));
        Assert.False(EmployeeDirectory.MayManageQualifications(Actor(staff, write, manage)));
        var editor = Actor(staff, write, read, edit);
        var manager = Actor(staff, write, read, manage);
        Assert.True(EmployeeDirectory.MayEditQualifications(editor));
        Assert.False(EmployeeDirectory.MayManageQualifications(editor));
        Assert.False(EmployeeDirectory.MayEditQualifications(manager));
        Assert.True(EmployeeDirectory.MayManageQualifications(manager));
    }
}
