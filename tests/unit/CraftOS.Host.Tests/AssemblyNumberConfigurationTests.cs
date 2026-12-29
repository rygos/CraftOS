using CraftOS.Catalog;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class AssemblyNumberConfigurationTests
{
    private static Guid Id(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");
    private static readonly Guid Tenant = Id(1), Actor = Id(2), Member = Id(3);

    [Fact]
    public void ConfigurationAuthorityIsExistingTenantCreatorNotOrdinarySubtypeRights()
    {
        var creator = new ModuleActor(Tenant, Actor, Member, true, new HashSet<string>());
        var editor = new ModuleActor(Tenant, Actor, Member, false, new HashSet<string>
        {
            "catalog.products.read", "catalog.assemblies.read",
            "catalog.assemblies.edit", "catalog.installation.edit"
        });
        // Existing creator rights are effective via Owner, not separately
        // assigned member grants. No new delegated configuration right here.
        Assert.True(creator.Can("catalog.assemblies.edit"));
        Assert.True(creator.Can("catalog.installation.edit"));
        Assert.True(CatalogService.CanConfigureAssemblyNumbers(creator));
        Assert.False(CatalogService.CanConfigureAssemblyNumbers(editor));
        Assert.False(CatalogService.CanConfigureAssemblyNumbers(new ModuleActor(Tenant, Actor, Member, false,
            new HashSet<string>())));
    }

    private static AssemblyNumberConfiguration Plan(AssemblyNumberMode mode = AssemblyNumberMode.Automatic,
        string pattern = "BG/{NR}", int digits = 3, long next = 11, long revision = 2) =>
        new(revision, mode, AssemblyNumberPattern.Parse(pattern, digits), next);

    [Fact]
    public void PreviewTokenPinsActualObservationAndProposedSettings()
    {
        var plan = Plan();
        string Token(Guid tenant, Guid actor, Guid member, long revision, long fence, long floor,
            AssemblyNumberConfiguration settings, long? first, long? history) =>
            CatalogService.AssemblyConfigurationToken(tenant, actor, member, revision, fence, floor, settings, first, history);
        var original = Token(Tenant, Actor, Member, 1, 7, 8, plan, 9, 10);
        Assert.Equal(64, original.Length);
        Assert.Equal(original, Token(Tenant, Actor, Member, 1, 7, 8, plan, 9, 10));
        Assert.NotEqual(original, Token(Id(9), Actor, Member, 1, 7, 8, plan, 9, 10));
        Assert.NotEqual(original, Token(Tenant, Id(9), Member, 1, 7, 8, plan, 9, 10));
        Assert.NotEqual(original, Token(Tenant, Actor, Id(9), 1, 7, 8, plan, 9, 10));
        Assert.NotEqual(original, Token(Tenant, Actor, Member, 2, 7, 8, plan, 9, 10));
        // Even a concurrent unrelated manual insertion that changed only
        // the protected fence invalidates the previously observed preview.
        Assert.NotEqual(original, Token(Tenant, Actor, Member, 1, 8, 8, plan, 9, 10));
        Assert.NotEqual(original, Token(Tenant, Actor, Member, 1, 7, 9, plan, 9, 10));
        Assert.NotEqual(original, Token(Tenant, Actor, Member, 1, 7, 8, Plan(AssemblyNumberMode.Manual), 9, 10));
        Assert.NotEqual(original, Token(Tenant, Actor, Member, 1, 7, 8, Plan(pattern: "BG/{NR}/1"), 9, 10));
        Assert.NotEqual(original, Token(Tenant, Actor, Member, 1, 7, 8, Plan(digits: 2), 9, 10));
        Assert.NotEqual(original, Token(Tenant, Actor, Member, 1, 7, 8, Plan(next: 12), 9, 10));
        Assert.NotEqual(original, Token(Tenant, Actor, Member, 1, 7, 8, Plan(revision: 3), 9, 10));
        Assert.NotEqual(original, Token(Tenant, Actor, Member, 1, 7, 8, plan, null, 10));
        Assert.NotEqual(original, Token(Tenant, Actor, Member, 1, 7, 8, plan, 9, null));
    }
}
