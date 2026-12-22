using System.Text.Json;
using System.Text.Json.Nodes;
using CraftOS.Context;
using CraftOS.HumanResources;
using CraftOS.HumanResources.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public class WorkModelTests
{
    private static readonly WorkModelInput Model = new(" Woche ", new(110, 120, 130, 140, 150, 0, 0),
        true, true, false, 110, 600);
    private static readonly DateOnly Start = new(2027, 1, 4);
    private static readonly WorkAssignmentInput Assignment = new(Guid.NewGuid(), 1, Start, null);
    private static readonly WorkAssignment Saved = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        Guid.NewGuid(), 1, Assignment.ModelId, 1, Start, null, false, Guid.NewGuid(), Guid.NewGuid(), DateTime.UnixEpoch);

    [Fact]
    public void EveryWeekdayIsExplicitAndZeroIsAValue()
    {
        var validated = WorkModelRules.Validate(Model);
        Assert.Equal("Woche", validated.Name);
        Assert.Equal([110, 120, 130, 140, 150, 0, 0],
            Enumerable.Range(0, 7).Select(offset => validated.Targets.For(Start.AddDays(offset).DayOfWeek)));
        Assert.Throws<ArgumentOutOfRangeException>(() => validated.Targets.For((DayOfWeek)7));
        var json = JsonSerializer.SerializeToNode(Model)!.AsObject();
        Assert.Equal(Model, json.Deserialize<WorkModelInput>());
        foreach (var day in Enum.GetNames<DayOfWeek>())
        {
            var incomplete = json.DeepClone();
            Assert.True(incomplete["Targets"]!.AsObject().Remove(day));
            Assert.Throws<JsonException>(() => incomplete.Deserialize<WorkModelInput>());
        }
        foreach (var flag in new[] { "CreditWork", "CreditTravel", "CreditBreak" })
        {
            var incomplete = json.DeepClone().AsObject();
            Assert.True(incomplete.Remove(flag));
            Assert.Throws<JsonException>(() => incomplete.Deserialize<WorkModelInput>());
        }
    }

    [Fact]
    public void InvalidProfilesDoNotInventDefaults()
    {
        foreach (var input in new WorkModelInput?[]
        {
            null, Model with { Name = "  " }, Model with { Name = "A\nB" }, Model with { Targets = null! },
            Model with { Targets = Model.Targets with { Sunday = -1 } },
            Model with { Targets = Model.Targets with { Monday = 1441 } },
            Model with { CreditWork = false, CreditTravel = false },
            Model with { MaximumShiftMinutes = 0 }, Model with { MinimumRestMinutes = -1 }
        }) Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() => WorkModelRules.Validate(input)).Failure);
    }

    [Fact]
    public void EffectiveSelectionPinsTheRevisionAndFiltersTheHeadBeforeDatesAndRevocation()
    {
        var v1 = new WorkModel(Saved.TenantId, Saved.CompanyId, Saved.ModelId, 1, Model.Name,
            110, 120, 130, 140, 150, 0, 0, true, true, false, 110, 600,
            Saved.ActorId, Saved.ActorMembershipId, Saved.OccurredAt);
        Assert.Equal(Model, v1.Details());
        var v2 = v1 with { Revision = 2, Monday = 60 };
        var models = new[] { v1, v2, v1 with { TenantId = Guid.NewGuid() },
            v1 with { CompanyId = Guid.NewGuid() } }.AsQueryable();
        AssignedWorkModel[] Read(DateOnly date, params WorkAssignment[] changes) =>
            WorkModelSelection.Overlapping(new[] { Saved,
                Saved with { EmployeeId = Guid.NewGuid(), Revision = 9 },
                Saved with { CompanyId = Guid.NewGuid(), Revision = 8 },
                Saved with { TenantId = Guid.NewGuid(), Revision = 7 } }.Concat(changes).AsQueryable(),
                models, Saved.TenantId, Saved.CompanyId, Saved.EmployeeId, date, date, date).ToArray();

        var monday = Assert.Single(Read(Start));
        Assert.Equal(1, monday.ModelRevision);
        Assert.Equal(110, monday.TargetMinutes);
        Assert.Equal(120, Assert.Single(Read(Start.AddDays(1))).TargetMinutes);
        Assert.Equal(0, Assert.Single(Read(Start.AddDays(5))).TargetMinutes);
        var closed = Saved with { Revision = 2, UntilExclusive = Start.AddDays(7) };
        var switched = Saved with { Id = Guid.NewGuid(), ModelRevision = 2, From = Start.AddDays(7) };
        Assert.Equal(110, Assert.Single(Read(Start, closed, switched)).TargetMinutes);
        Assert.Empty(Read(Start.AddDays(7), closed));
        Assert.Equal(60, Assert.Single(Read(Start.AddDays(7), closed, switched)).TargetMinutes);
        Assert.Empty(Read(Start, Saved with { Revision = 2, Revoked = true }));
    }

    [Fact]
    public void RevisionCheckRejectsStaleOrInvalidChanges()
    {
        Assert.Equal(2, WorkModelRules.Next(1, 1));
        Assert.Equal(Assignment, Saved.Details());
        Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() => WorkModelRules.Next(1, 2)).Failure);
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() => WorkModelRules.Next(0, 1)).Failure);
        Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() =>
            WorkModelRules.Next(long.MaxValue, long.MaxValue)).Failure);
    }

    [Fact]
    public void AdjacentAndRevokedWindowsAreFreeButAnOpenEndedAssignmentExcludesLaterOnes()
    {
        var saved = new WorkAssignmentVersion(Saved.Id, Saved.Revision, Saved.Details(), false,
            Saved.ActorMembershipId, Saved.OccurredAt);
        var before = Assignment with { From = Start.AddDays(-1), UntilExclusive = Start };
        Assert.Equal(before, WorkModelRules.Validate(before, [saved]));
        var next = Assignment with { From = Start.AddDays(1), ModelRevision = 2 };
        Assert.Equal(next, WorkModelRules.Validate(next, [saved with { Details = Assignment with { UntilExclusive = next.From } }]));
        Assert.Equal(next, WorkModelRules.Validate(next, [saved with { Revoked = true }]));
        foreach (var overlapping in new[] { next, before with { UntilExclusive = Start.AddDays(1) }, Assignment })
            Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() =>
                WorkModelRules.Validate(overlapping, [saved])).Failure);
    }

    [Fact]
    public void InvalidAssignmentWindowsAndUnpinnedModelsAreRejected()
    {
        foreach (var input in new WorkAssignmentInput?[]
        {
            null, Assignment with { ModelId = Guid.Empty }, Assignment with { ModelRevision = 0 },
            Assignment with { From = default }, Assignment with { UntilExclusive = Start },
            Assignment with { UntilExclusive = Start.AddDays(-1) }, Assignment with { UntilExclusive = DateOnly.MaxValue }
        }) Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() =>
            WorkModelRules.Validate(input, [])).Failure);
    }
}
