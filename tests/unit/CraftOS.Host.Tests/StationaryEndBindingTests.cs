using CraftOS.Context;
using CraftOS.TimeTracking;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class StationaryEndBindingTests
{
    [Fact]
    public void EachTapBindsTheLivePersonAndBothRegisteredRevisions()
    {
        var scope = new StampScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var workplace = new StampWorkplace(scope, Guid.NewGuid());
        var actor = new ModuleActor(scope.TenantId, Guid.NewGuid(), Guid.NewGuid(), false, new HashSet<string>());
        var proof = new StationaryEndProof(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            workplace, actor.UserId, actor.MembershipId, Guid.NewGuid(), 1, Guid.NewGuid(), 2);
        var attempt = new StationaryEndAttempt(proof.ChallengeId);
        Assert.Equal(nameof(StationaryEndAttempt), attempt.ToString());
        proof.Check(workplace, actor, proof.EventId, attempt);
        Assert.Equal(nameof(StationaryEndProof), proof.ToString());
        var foreign = new ModuleActor(Guid.NewGuid(), actor.UserId, actor.MembershipId, false, new HashSet<string>());
        Assert.Equal(Failure.Forbidden, Assert.Throws<ModuleException>(() =>
            proof.Check(workplace, foreign, proof.EventId, attempt)).Failure);
        StationaryEndProof[] rejected =
        [
            proof with { ChallengeId = Guid.Empty }, proof with { ChallengeId = Guid.NewGuid() },
            proof with { TerminalSessionId = Guid.Empty },
            proof with { EventId = Guid.NewGuid() }, proof with { CaseId = Guid.Empty },
            proof with { Workplace = workplace with { BranchId = Guid.NewGuid() } },
            proof with { Workplace = workplace with { Person = scope with { TenantId = Guid.NewGuid() } } },
            proof with { Workplace = workplace with { Person = scope with { CompanyId = Guid.NewGuid() } } },
            proof with { Workplace = workplace with { Person = scope with { EmployeeId = Guid.NewGuid() } } },
            proof with { UserId = Guid.NewGuid() }, proof with { MembershipId = Guid.NewGuid() },
            proof with { TerminalId = Guid.Empty }, proof with { TerminalRevision = 0 },
            proof with { CardAssignmentId = Guid.Empty }, proof with { CardRevision = -1 }
        ];
        foreach (var wrong in rejected)
            Assert.Equal(Failure.Forbidden, Assert.Throws<ModuleException>(() =>
                wrong.Check(workplace, actor, proof.EventId, attempt)).Failure);
    }

    [Fact]
    public void StationaryRegistrationRequiresExactlyOneCurrentCardBeforeHistory()
    {
        var scope = new StampScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var terminal = Guid.NewGuid();
        var card = Guid.NewGuid();
        var active = new StampAssignment(scope, card, true);
        var other = active with { Scope = scope with { EmployeeId = Guid.NewGuid() } };
        var source = new StampConnection(terminal, StampChannel.StationaryNfc, true, [active]);
        Assert.True(source.AllowsStationaryEnd(scope, terminal, card));
        Assert.False(source.AllowsStationaryEnd(scope, Guid.NewGuid(), card));
        Assert.False(source.AllowsStationaryEnd(scope, terminal, Guid.Empty));
        Assert.False((source with { Assignments = [active with { Scope = default }] })
            .AllowsStationaryEnd(default, terminal, card));
        Assert.False((source with { Enabled = false }).AllowsStationaryEnd(scope, terminal, card));
        Assert.False((source with { Channel = StampChannel.Mobile }).AllowsStationaryEnd(scope, terminal, card));
        Assert.False((source with { Assignments = [active with { Active = false }] })
            .AllowsStationaryEnd(scope, terminal, card));
        Assert.False((source with { Assignments = [other] }).AllowsStationaryEnd(scope, terminal, card));
        Assert.False((source with { Assignments = [active, other] }).AllowsStationaryEnd(scope, terminal, card));
    }

    [Fact]
    public void TerminalHasOneOperationAndTheReceiptHasNoPersonalOrCardFields()
    {
        var method = Assert.Single(typeof(IStationaryEndReceiver).GetMethods());
        Assert.Equal(nameof(IStationaryEndReceiver.Receive), method.Name);
        Assert.Equal([typeof(Guid), typeof(Guid), typeof(Guid), typeof(StationaryEndAttempt), typeof(CancellationToken)],
            method.GetParameters().Select(p => p.ParameterType));
        Assert.False(typeof(IStationaryEndReceiver).IsAssignableFrom(typeof(PendingStampJournal)));
        Assert.Equal(["At", "Created", "EventId"], typeof(StationaryEndReceipt).GetProperties()
            .Select(p => p.Name).Order(StringComparer.Ordinal));
    }
}
