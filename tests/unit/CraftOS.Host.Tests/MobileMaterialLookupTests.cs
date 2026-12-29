using CraftOS.Catalog;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class MobileMaterialLookupTests
{
    private static readonly Guid Tenant = Guid.NewGuid(), Product = Guid.NewGuid(), Variant = Guid.NewGuid();
    private static readonly MarkView Label = new(Guid.NewGuid(), Variant, "seal-Ab01",
        "https://example.invalid/fixture-only", "batch1", null);
    private static readonly MobileMaterialVariantEvidence Active = new(Tenant, Product, Variant, 7, false);

    [Fact]
    public void ScanIsOrdinalAndQrRemainsLiteralText()
    {
        var barcode = new Scan("barcode", Label.Barcode);
        var qr = new Scan("qr", Label.Qr);
        Assert.Equal(Label.Barcode, MobileMaterialLookupRules.ExactCode(barcode));
        Assert.Equal(Label.Qr, MobileMaterialLookupRules.ExactCode(qr));
        Assert.Equal(Label, MobileMaterialLookupRules.SingleLabel(barcode, [Label]));
        Assert.Equal(Label, MobileMaterialLookupRules.SingleLabel(qr, [Label]));
        Assert.Equal(Failure.Unavailable, Assert.Throws<ModuleException>(() =>
            MobileMaterialLookupRules.SingleLabel(new("barcode", "SEAL-AB01"), [Label])).Failure);
    }

    [Theory]
    [InlineData("BARCODE", "seal-Ab01")]
    [InlineData("barcode", " seal-Ab01")]
    [InlineData("barcode", "seal-Ab01 ")]
    [InlineData("qr", "fixture\nonly")]
    [InlineData("barcode", "ä")]
    [InlineData("qr", null)]
    public void InvalidScanIsNeverNormalized(string kind, string? code) =>
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() =>
            MobileMaterialLookupRules.ExactCode(new(kind, code))).Failure);

    [Fact]
    public void ExactLimitsAndDuplicateLabelsFailBeforeAnyVariantSelection()
    {
        Assert.Equal(new string('A', 96), MobileMaterialLookupRules.ExactCode(new("barcode", new string('A', 96))));
        Assert.Equal(new string('Q', 200), MobileMaterialLookupRules.ExactCode(new("qr", new string('Q', 200))));
        Assert.Throws<ModuleException>(() => MobileMaterialLookupRules.ExactCode(new("barcode", new string('A', 97))));
        Assert.Throws<ModuleException>(() => MobileMaterialLookupRules.ExactCode(new("qr", new string('Q', 201))));
        var scan = new Scan("barcode", Label.Barcode);
        foreach (var matches in new MarkView[][] { [], [Label, Label with { Id = Guid.NewGuid() }] })
            Assert.Equal(Failure.Unavailable, Assert.Throws<ModuleException>(() =>
                MobileMaterialLookupRules.SingleLabel(scan, matches)).Failure);
    }

    [Fact]
    public void OnlyOneExactActiveProductVariantRevisionCanLeaveTheLookup()
    {
        var result = MobileMaterialLookupRules.ActiveVariant(Tenant, Label, [Active]);
        Assert.Equal(new ExactMobileMaterialLabel(Tenant, Product, Variant, 7, Label), result);
        foreach (var matches in new MobileMaterialVariantEvidence[][]
        {
            [], [Active, Active], [Active with { Retired = true }],
            [Active with { TenantId = Guid.NewGuid() }], [Active with { ProductId = Guid.Empty }],
            [Active with { VariantId = Guid.NewGuid() }], [Active with { CatalogRevision = 0 }]
        })
            Assert.Equal(Failure.Unavailable, Assert.Throws<ModuleException>(() =>
                MobileMaterialLookupRules.ActiveVariant(Tenant, Label, matches)).Failure);
    }

    [Fact]
    public async Task InternalReadUsesExistingCatalogPermissionAndRejectsForeignActorBeforeDatabase()
    {
        // No provider/connection: unexpected database access would fail this
        // test (rather than reaching any live database).
        await using var db = new CatalogDbContext(new DbContextOptionsBuilder<CatalogDbContext>().Options);
        var scan = new Scan("barcode", Label.Barcode);
        foreach (var actor in new[]
        {
            new ModuleActor(Tenant, Guid.NewGuid(), Guid.NewGuid(), false, new HashSet<string>()),
            new ModuleActor(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), false,
                new HashSet<string> { "catalog.products.read" }),
            new ModuleActor(Tenant, Guid.NewGuid(), Guid.Empty, false,
                new HashSet<string> { "catalog.products.read" })
        })
        {
            var catalog = new CatalogService(db, new Gate(actor));
            var failure = await Assert.ThrowsAsync<ModuleException>(() =>
                catalog.ReadExactMobileMaterialLabel(Tenant, scan, TestContext.Current.CancellationToken));
            Assert.Equal(Failure.Forbidden, failure.Failure);
        }
    }

    private sealed class Gate(ModuleActor actor) : ITenantGate
    {
        public Task<T> WithActor<T>(Guid tenantId, Func<ModuleActor, Task<T>> action, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return action(actor);
        }
    }
}
