using System.Text.Json;
using CraftOS.Context;
using CraftOS.HumanResources;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public class OwnWorkDayTests
{
    private static ModuleActor Actor(params string[] rights) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), false, rights.ToHashSet());
    private static readonly DateOnly Day = new(2027, 1, 5);
    private static readonly DateTimeOffset Start = new(2027, 1, 5, 6, 0, 0, TimeSpan.Zero);
    private static readonly AssignedWorkModel Model = new(Guid.NewGuid(), 3, Day, null, Guid.NewGuid(), 2,
        "Testwoche", 110, true, true, false, 110, 600);

    [Fact]
    public void StaffReadEditAndOwnEvaluationRemainIndependent()
    {
        var required = new[] { "personnel.staff.read", "personnel.staff.edit",
            "personnel.workmodels.read", "personnel.workmodels.edit" };
        Assert.True(EmployeeDirectory.MayEditWorkModels(Actor(required)));
        foreach (var missing in required)
            Assert.False(EmployeeDirectory.MayEditWorkModels(Actor(required.Except([missing]).ToArray())));
        var reader = Actor("personnel.staff.read", "personnel.workmodels.read");
        Assert.True(EmployeeDirectory.MayReadWorkModels(reader));
        Assert.False(EmployeeDirectory.MayEditWorkModels(reader));
        Assert.False(EmployeeDirectory.MayReadWorkModels(Actor("personnel.workmodels.read")));
        Assert.False(EmployeeDirectory.MayReadWorkModels(Actor("personnel.staff.read")));
        Assert.False(OwnWorkDay.Allowed(Actor(required)));
        Assert.False(OwnWorkDay.Allowed(Actor("timetracking.self.evaluate")));
        Assert.False(OwnWorkDay.Allowed(Actor("timetracking.self.read")));
        var self = Actor("timetracking.self.read", "timetracking.self.evaluate");
        Assert.True(OwnWorkDay.Allowed(self));
        Assert.False(EmployeeDirectory.MayReadWorkModels(self));
    }

    [Fact]
    public void OnlyEffectiveWorkChangesTheDayAndPriorCorrectionsChangeOnlyRest()
    {
        var key = new TimesheetKey(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var end = Start.AddHours(2);
        var original = new RecordedShift(key, Start, end, [new(TimeKind.Work, Start, end)]);
        var corrected = CorrectionRules.Apply(original, Start.AddMinutes(90).AddTicks(-1).UtcTicks);
        var prior = new PreviousEnd(new(key with { Id = Guid.NewGuid() }, 0, null), Start.AddHours(-10));
        var before = OwnWorkDay.Project(Day, [Model], [new(original, original, 0)], prior, DateTime.UnixEpoch).View;
        Assert.Equal("72000000000", before.TotalsTicks.Work);
        Assert.Equal("6000000000", before.DifferenceTicks);
        Assert.Equal("MaximumPerShift", Assert.Single(Assert.Single(before.Shifts).Warnings).Kind);

        var after = OwnWorkDay.Project(Day, [Model], [new(original, corrected, 1, Guid.NewGuid())],
            new(prior.Shift with { Version = 1, CorrectionId = Guid.NewGuid() }, prior.End.AddTicks(1)),
            DateTime.UnixEpoch).View;
        Assert.Equal("Available", after.Status);
        Assert.Equal("53999999999", after.CreditedTicks);
        Assert.Equal("-12000000001", after.DifferenceTicks);
        Assert.Equal("0", after.OvertimeTicks);
        Assert.Equal(2, after.Model!.ModelRevision);
        Assert.Equal(3, after.Model.AssignmentRevision);
        var check = Assert.Single(after.Shifts);
        Assert.Equal(key.Id, check.SheetId);
        Assert.Equal(1, check.Version);
        Assert.Equal("359999999999", check.RestTicks);
        Assert.Equal("MinimumRest", Assert.Single(check.Warnings).Kind);
        Assert.Equal(TimeSpan.FromHours(2), original.Totals.Work);
        var json = JsonSerializer.Serialize(after);
        Assert.DoesNotContain(key.EmployeeId.ToString(), json);
        Assert.DoesNotContain("Membership", json);
        Assert.DoesNotContain("Reason", json);
    }

    [Fact]
    public void IndeterminateDaysDoNotPublishAnArbitrarilySelectedProfile()
    {
        var day = OwnWorkDay.Project(Day, [Model, Model], [], null, DateTime.UnixEpoch).View;
        Assert.Equal("AmbiguousModel", day.Status);
        Assert.Null(day.Model);
        Assert.Null(day.TargetTicks);
        Assert.Null(day.DifferenceTicks);
        var missing = OwnWorkDay.Project(Day, [], [], null, DateTime.UnixEpoch).View;
        Assert.Equal("MissingModel", missing.Status);
        Assert.Null(missing.CreditedTicks);
    }
}
