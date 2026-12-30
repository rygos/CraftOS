using CraftOS.Context;
using CraftOS.Identity;
using CraftOS.Identity.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class TransferVotePermissionTests
{
    [Theory]
    [InlineData("timetracking.transfer.payroll.original.vote")]
    [InlineData("timetracking.transfer.payroll.new.vote")]
    [InlineData("timetracking.transfer.projects.original.vote")]
    [InlineData("timetracking.transfer.projects.new.vote")]
    public void OnlyAnIndividualDecisionCanSupplyTheRight(string right)
    {
        var tenant = Guid.NewGuid();
        var legacy = PermissionNames.ReceivePayrollPeriods;
        var damaged = new PermissionRole(tenant, Guid.NewGuid(), "Alt", "ALT", [right, legacy]);
        var member = new MemberPolicy(tenant, Guid.NewGuid(), Guid.NewGuid(), [damaged.Id], [], []);
        Assert.True(PermissionNames.Known(right));
        Assert.True(PermissionNames.DirectTransferVote(right));
        Assert.Equal([legacy], PermissionScope.Resolve(member, [damaged]));
        var allowed = member with { Allow = [right] };
        Assert.Equal([legacy, right], PermissionScope.Resolve(allowed, [damaged]));
        Assert.Equal([legacy], PermissionScope.Resolve(allowed with { Deny = [right] }, [damaged]));
        Assert.True(PermissionScope.ChangesTransferVotes(null, allowed));
        Assert.True(PermissionScope.ChangesTransferVotes(allowed, member));
        Assert.True(PermissionScope.ChangesTransferVotes(member, member with { Deny = [right] }));
        Assert.True(PermissionScope.ChangesTransferVotes(member with { Deny = [right] }, member));
        Assert.False(PermissionScope.ChangesTransferVotes(allowed, allowed with { Allow = [legacy, right] }));
        Assert.False(PermissionScope.ChangesTransferVotes(null, member with { Allow = [legacy] }));

        var owner = new ModuleActor(tenant, member.UserId, member.MembershipId, true, new HashSet<string>());
        var cached = new ModuleActor(tenant, member.UserId, member.MembershipId, false, new HashSet<string> { right, legacy });
        Assert.False(owner.Can(right));
        Assert.False(cached.Can(right));
        Assert.True(owner.Can(legacy));
        Assert.True(cached.Can(legacy));
    }
}
