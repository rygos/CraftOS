using CraftOS.CRM;
using CraftOS.CRM.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class AddressRuleTests
{
    [Fact]
    public void PostalCodesAreTextAndCountryCodesAreNormalized()
    {
        var tenant = Guid.NewGuid();
        var customer = Guid.NewGuid();
        var id = Guid.NewGuid();
        Assert.Equal(new CustomerAddress(tenant, customer, id, "property", "West 3", "00132", "Ort", "DE", 2),
            AddressRules.Location(tenant, customer, id, 2, new("property", " West 3", "00132", "Ort ", "de")));
    }

    [Theory]
    [InlineData("home", "DE")]
    [InlineData("site", "DEU")]
    [InlineData("billing", "D1")]
    [InlineData("delivery", "ÄÖ")]
    public void AddressKindsAndCountriesAreBounded(string kind, string country)
    {
        var error = Assert.Throws<CustomerException>(() => AddressRules.Location(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), 1, new(kind, "West 3", "DE 111", "Stadt", country)));
        Assert.Equal(CustomerError.Invalid, error.Error);
    }

    [Fact]
    public void APartyCanHaveSeveralRolesButEachRoleHasOnlyOneParty()
    {
        var party = Guid.NewGuid();
        AddressRules.Validate([], [new("principal", party), new("recipient", party)]);
        Assert.Throws<CustomerException>(() => AddressRules.Validate([], [new("owner", party), new("owner", Guid.NewGuid())]));
        Assert.Throws<CustomerException>(() => AddressRules.Validate([], [new("member", party)]));
        Assert.Throws<CustomerException>(() => AddressRules.Validate([new("delivery", Guid.Empty)], []));
        Assert.Throws<CustomerException>(() => AddressRules.Validate(null, []));
        Assert.Throws<CustomerException>(() => AddressRules.Validate([], null));
    }
}
