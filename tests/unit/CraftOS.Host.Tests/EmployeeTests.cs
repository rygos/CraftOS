using CraftOS.Context;
using CraftOS.HumanResources;
using CraftOS.HumanResources.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class EmployeeTests
{
    private readonly Guid branch = Guid.NewGuid();
    private readonly Guid team = Guid.NewGuid();
    private readonly Guid member = Guid.NewGuid();
    private Workplace Options => new([new(branch, "HH", "Hamburg")],
        [new(team, "Montage", branch)], [new(member, "Mira")]);
    private EmployeeDetails Details => new(" Kim Berger ", " Montage ", branch, team, true, null);

    [Fact]
    public void IdentityAndAccountRemainIndependentDuringEdits()
    {
        Assert.Equal("HH-42", EmployeeRules.Number(" hh-42 "));
        var edit = EmployeeRules.Validate(Details, Options with { Accounts = [] }, member, false);
        Assert.Equal("Kim Berger", edit.Name);
        Assert.Equal(member, edit.MembershipId);
        Assert.Null(EmployeeRules.Validate(Details with { ChangeAccount = true }, Options, member, true).MembershipId);
    }

    [Fact]
    public void LinkingRequiresSeparatePermissionAndAnActiveCompanyMember()
    {
        var request = Details with { ChangeAccount = true, MembershipId = member };
        Assert.Equal(Failure.Forbidden,
            Assert.Throws<ModuleException>(() => EmployeeRules.Validate(request, Options, null, false)).Failure);
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() =>
            EmployeeRules.Validate(request, Options with { Accounts = [] }, null, true)).Failure);
        Assert.Equal(member, EmployeeRules.Validate(request, Options, null, true).MembershipId);
    }

    [Fact]
    public void BranchBoundTeamCannotBeAssignedAcrossLocations()
    {
        var places = Options with { Branches = [.. Options.Branches, new(Guid.NewGuid(), "HL", "Lübeck")] };
        Assert.Throws<ModuleException>(() => EmployeeRules.Validate(Details with { BranchId = places.Branches[1].Id },
            places, null, true));
        Assert.Throws<ModuleException>(() => EmployeeRules.Validate(Details with { BranchId = null }, places, null, true));
        Assert.Equal(team, EmployeeRules.Validate(Details, places, null, true).TeamId);
    }

    [Theory]
    [InlineData("  ")]
    [InlineData("-4")]
    [InlineData("P 302")]
    [InlineData("P\n12")]
    [InlineData("000000000000000000000000000000001")]
    public void InvalidNumbersCannotReachStorage(string number) =>
        Assert.Throws<ModuleException>(() => EmployeeRules.Number(number));
}
