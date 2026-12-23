using System.Text.Json;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class WarningEvidenceTests
{
    private const string Read = "timetracking.self.read";
    private const string Review = "timetracking.warnings.read";
    private const string Confirm = "timetracking.warnings.acknowledge";

    [Fact]
    public void BothExplicitRightsAreSeparateAndTheOwnerBypassDoesNotApply()
    {
        static ModuleActor Actor(bool owner, params string[] grants) =>
            new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), owner, grants.ToHashSet());
        foreach (var actor in new[] { Actor(true), Actor(false, Read, Confirm), Actor(false, Review, Confirm),
                     Actor(false, Read, "personnel.staff.read", "personnel.workmodels.edit") })
        {
            Assert.False(WorkWarnings.Allowed(actor, false));
            Assert.False(WorkWarnings.Allowed(actor, true));
        }
        var reader = Actor(false, Read, Review);
        Assert.True(WorkWarnings.Allowed(reader, false));
        Assert.False(WorkWarnings.Allowed(reader, true));
        Assert.True(WorkWarnings.Allowed(Actor(false, Read, Review, Confirm), true));
    }

    [Fact]
    public void SelectionIsSpecificToDayAndBothCurrentBindings()
    {
        var actor = new ModuleActor(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), false, new HashSet<string>());
        var person = new WarningEmployee(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var user = Guid.NewGuid();
        var reviewer = Guid.NewGuid();
        var company = Guid.NewGuid();
        var day = new DateOnly(2027, 1, 5);
        var initial = WarningEvidence.Subject(actor, reviewer, company, day, person, user);
        Assert.Equal(initial, WarningEvidence.Subject(actor, reviewer, company, day, person, user));
        foreach (var next in new[] { person with { BranchId = Guid.NewGuid() },
                     person with { EmployeeId = Guid.NewGuid() }, person with { MembershipId = Guid.NewGuid() } })
            Assert.NotEqual(initial, WarningEvidence.Subject(actor, reviewer, company, day, next, user));
        Assert.NotEqual(initial, WarningEvidence.Subject(actor, reviewer, company, day.AddDays(1), person, user));
        Assert.NotEqual(initial, WarningEvidence.Subject(actor, reviewer, company, day, person, Guid.NewGuid()));
        Assert.NotEqual(initial, WarningEvidence.Subject(actor, reviewer, Guid.NewGuid(), day, person, user));
        Assert.NotEqual(initial, WarningEvidence.Subject(actor, Guid.NewGuid(), company, day, person, user));
        var rejoined = new ModuleActor(actor.TenantId, actor.UserId, Guid.NewGuid(), false, new HashSet<string>());
        Assert.NotEqual(initial, WarningEvidence.Subject(rejoined, reviewer, company, day, person, user));
    }

    [Fact]
    public void EvidenceRetainsAllStructuralCoordinatesAndExactTicksAcrossIndependentCalculations()
    {
        var key = new TimesheetKey(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var previous = new WarningShift(key with { Id = Guid.NewGuid() }, 1, Guid.NewGuid());
        var start = new DateTimeOffset(2027, 10, 31, 0, 30, 0, TimeSpan.Zero);
        var end = start.AddHours(1).AddTicks(1);
        var rest = new TimeWarning(TimeWarningKind.MinimumRest, start, end, end - start, TimeSpan.FromHours(2));
        var model = new WarningModel(Guid.NewGuid(), 4, Guid.NewGuid(), 5);
        var basis = new WarningBasis(rest, new(key, 2, Guid.NewGuid()), previous, [model]);
        var first = WarningEvidence.From(basis);
        Assert.Equal(first, WarningEvidence.From(basis with { Models = [model] }));
        Assert.Equal(first, WarningEvidence.From(basis with { Warning = rest with
            { StartUtc = start.ToOffset(TimeSpan.FromHours(2)), EndUtc = end.ToOffset(TimeSpan.FromHours(1)) } }));
        Assert.Matches("^[0-9A-F]{64}$", first.Reference);
        using var stored = JsonDocument.Parse(first.Document);
        var root = stored.RootElement;
        Assert.Equal(1, root.GetProperty("Format").GetInt32());
        Assert.Equal("MinimumRest", root.GetProperty("Kind").GetString());
        Assert.Equal(start.UtcTicks, root.GetProperty("StartTicks").GetInt64());
        Assert.Equal(end.UtcTicks, root.GetProperty("EndTicks").GetInt64());
        Assert.Equal(36000000001, root.GetProperty("ActualTicks").GetInt64());
        Assert.Equal(rest.Limit.Ticks, root.GetProperty("LimitTicks").GetInt64());
        Assert.Equal(key.Id, root.GetProperty("Current").GetProperty("TimesheetId").GetGuid());
        Assert.Equal(previous.CorrectionId, root.GetProperty("Previous").GetProperty("CorrectionId").GetGuid());
        Assert.Equal(model, root.GetProperty("Models")[0].Deserialize<WarningModel>());

        foreach (var change in new[]
        {
            basis with { Previous = previous with { Version = 2, CorrectionId = Guid.NewGuid() } },
            basis with { Current = basis.Current with { Version = 3, CorrectionId = Guid.NewGuid() } },
            basis with { Models = [model with { AssignmentRevision = 5 }] },
            basis with { Models = [model with { ModelRevision = 6 }] },
            basis with { Warning = rest with { EndUtc = end.AddTicks(1), Actual = rest.Actual.Add(TimeSpan.FromTicks(1)) } }
        }) Assert.NotEqual(first.Reference, WarningEvidence.From(change).Reference);
    }
}
