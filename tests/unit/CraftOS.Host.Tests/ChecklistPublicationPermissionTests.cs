using CraftOS.Context;
using CraftOS.Identity;
using CraftOS.Identity.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class ChecklistPublicationPermissionTests
{
    [Fact]
    public void PublicationIsAssignableButNeverEffectiveOrInherited()
    {
        const string right = "fieldservice.checklists.publish";
        const string other = PermissionNames.EditGroups;
        var tenant = Guid.NewGuid();
        var role = new PermissionRole(tenant, Guid.NewGuid(), "Alt", "ALT", [right, other]);
        var member = new MemberPolicy(tenant, Guid.NewGuid(), Guid.NewGuid(), [role.Id], [], []);
        var allowed = member with { Allow = [right] };
        var denied = member with { Deny = [right] };

        Assert.True(PermissionNames.Known(right));
        Assert.True(PermissionNames.PersonalOnly(right));
        Assert.False(PermissionNames.DirectTransferVote(right));
        Assert.False(PermissionScope.ChangesTransferVotes(null, allowed));
        Assert.True(PermissionScope.ChangesPersonalRights(null, allowed));
        Assert.True(PermissionScope.ChangesPersonalRights(allowed, member));
        Assert.True(PermissionScope.ChangesPersonalRights(member, denied));
        Assert.True(PermissionScope.ChangesPersonalRights(denied, member));
        Assert.True(PermissionScope.ChangesPersonalRights(allowed, denied));
        Assert.False(PermissionScope.ChangesPersonalRights(allowed, allowed with { Allow = [other, right] }));
        Assert.Equal([other], PermissionScope.Resolve(member, [role]));
        Assert.Equal([other], PermissionScope.Resolve(allowed, [role]));
        Assert.Equal([other], PermissionScope.Resolve(denied, [role]));
        Assert.Empty(PermissionScope.Resolve(allowed, []));

        var owner = new ModuleActor(tenant, member.UserId, member.MembershipId, true, new HashSet<string>());
        var cached = new ModuleActor(tenant, member.UserId, member.MembershipId, false, new HashSet<string> { right, other });
        Assert.False(owner.Can(right));
        Assert.False(cached.Can(right));
        Assert.True(owner.Can(other));
        Assert.True(cached.Can(other));
    }
}
