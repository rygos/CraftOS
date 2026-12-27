using CraftOS.Tenancy;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class TenantTests
{
    private sealed record Actor(Guid UserId, bool CanCreate) : ITenantActor
    {
        public Guid? TokenMembershipId => null;
        public Task<TenantPermissions> Permissions(Guid tenantId, Guid membershipId, CancellationToken ct) =>
            Task.FromResult(new TenantPermissions(false, false));
        public Task<bool> IsKnownAccount(Guid id, CancellationToken ct) => Task.FromResult(id == UserId);
    }

    private static readonly UnusedPolicies Unused = new();

    private sealed class UnusedPolicies : ICompanyFeatures, INumberRules, ITenantMemberLabels
    {
        public Task<TenantMemberIdentity[]> Read(Guid[] members, CancellationToken ct) => throw new InvalidOperationException();
        public bool Licensed(Guid tenantId, Guid companyId, string code) => throw new InvalidOperationException();
        public bool SyntheticProfiles => throw new InvalidOperationException();
        public string? Prefix(string? value) => throw new InvalidOperationException();
        public string? Format(string prefix, long sequence, string separator = "-", int digits = 6) => throw new InvalidOperationException();
    }

    // No provider: these preconditions have to hold even before opening a connection.
    private static TenancyDbContext Context() => new(new DbContextOptionsBuilder<TenancyDbContext>().Options);

    [Fact]
    public async Task MissingActorCannotReadMemberships()
    {
        await using var db = Context();
        var tenants = new TenantService(db, new Actor(Guid.Empty, true), Unused, Unused, new CompanyExportQueue(), Unused);
        var error = await Assert.ThrowsAsync<TenantException>(() => tenants.List(TestContext.Current.CancellationToken));
        Assert.Equal(Reason.Forbidden, error.Reason);
    }

    [Fact]
    public async Task CreatingRequiresExplicitPermissionBeforeDatabaseAccess()
    {
        await using var db = Context();
        var tenants = new TenantService(db, new Actor(Guid.NewGuid(), false), Unused, Unused, new CompanyExportQueue(), Unused);
        var error = await Assert.ThrowsAsync<TenantException>(() =>
            tenants.Create(Guid.NewGuid(), "Testbetrieb", TestContext.Current.CancellationToken));
        Assert.Equal(Reason.Forbidden, error.Reason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("Betrieb\nNord")]
    [InlineData("\tWerkstatt")]
    public async Task RejectsMissingOrControlCharactersBeforeTrimming(string? name)
    {
        await using var db = Context();
        var tenants = new TenantService(db, new Actor(Guid.NewGuid(), true), Unused, Unused, new CompanyExportQueue(), Unused);
        var error = await Assert.ThrowsAsync<TenantException>(() =>
            tenants.Create(Guid.NewGuid(), name, TestContext.Current.CancellationToken));
        Assert.Equal(Reason.Invalid, error.Reason);
    }

    [Fact]
    public async Task RejectsOversizeNameOrMissingRequestId()
    {
        await using var db = Context();
        var tenants = new TenantService(db, new Actor(Guid.NewGuid(), true), Unused, Unused, new CompanyExportQueue(), Unused);
        var ct = TestContext.Current.CancellationToken;
        var longName = await Assert.ThrowsAsync<TenantException>(() => tenants.Create(Guid.NewGuid(), new string('a', 121), ct));
        var missing = await Assert.ThrowsAsync<TenantException>(() => tenants.Create(Guid.Empty, "Betrieb", ct));
        Assert.Equal(Reason.Invalid, longName.Reason);
        Assert.Equal(Reason.Invalid, missing.Reason);
    }
}
