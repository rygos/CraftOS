using CraftOS.CRM;
using CraftOS.CRM.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class CustomerRuleTests
{
    [Theory]
    [InlineData("  kd-1.b_4 ", "KD-1.B_4")]
    [InlineData("0", "0")]
    [InlineData("12345678901234567890123456789012", "12345678901234567890123456789012")]
    public void NumbersAreStableAcrossCultures(string value, string number) =>
        Assert.Equal(number, CustomerRules.Number(value));

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("_123")]
    [InlineData("123456789012345678901234567890123")]
    [InlineData("K\n1")]
    [InlineData("K / 1")]
    [InlineData("Δ")]
    public void InvalidNumbersFailBeforeStorage(string? value) =>
        Assert.Equal(CustomerError.Invalid, Assert.Throws<CustomerException>(() => CustomerRules.Number(value)).Error);

    [Fact]
    public void ContactReferencesNeverDoubleAsAnUpdate()
    {
        var id = Guid.NewGuid();
        var link = new ContactInput(id, null, null, null);
        Assert.Equal([id], CustomerRules.References([link, new(null, "Ada", null, null)]));
        foreach (var invalid in new[] { link with { Id = Guid.Empty }, link with { Name = "" },
            link with { Email = "new@example.test" }, link with { Phone = "030" } })
            Assert.Throws<CustomerException>(() => CustomerRules.References([invalid]));
        Assert.Throws<CustomerException>(() => CustomerRules.References([link, link]));
    }

    [Fact]
    public void AContactMustHaveANameAndOnlyAnOptionalPlainAddress()
    {
        var tenant = Guid.NewGuid();
        var id = Guid.NewGuid();
        Assert.Equal(new Contact(tenant, id, "Ada", "ada@example.test", null, 2),
            CustomerRules.Person(tenant, id, 2, " Ada ", " ada@example.test ", " "));
        Assert.Throws<CustomerException>(() => CustomerRules.Person(tenant, id, 1, " ", null, null));
        Assert.Throws<CustomerException>(() => CustomerRules.Person(tenant, id, 1, "Ada", "Ada <ada@example.test>", null));
        Assert.Throws<CustomerException>(() => CustomerRules.Person(tenant, id, 1, "Ada", null, "()+"));
    }
}
