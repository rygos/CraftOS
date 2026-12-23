using CraftOS.Catalog;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class AssemblyCreationIntentTests
{
    private static Guid Id(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");
    private static readonly Guid Tenant = Id(1), Actor = Id(2), Member = Id(3), Request = Id(4);
    private static NewAssembly Service() => new(" bg/1 ", "service", " stk ", null,
        new(" Montage ", " Erstfassung ", null, [new("2.00", "15.0000"), new("3", "7.5")]), Request, 0);
    private static NewAssembly Kit() => new(null, "kit", "STK", Id(8), new("Set", "Erstfassung",
        [new("1.500000", Id(5), " stk ", null), new("2", null, null, Id(6))], null), Request, 3);
    private static byte[] Digest(NewAssembly input, Guid? tenant = null, Guid? actor = null, Guid? member = null) =>
        AssemblyCreationIntent.Parse(input).Digest(tenant ?? Tenant, actor ?? Actor, member ?? Member);

    [Fact]
    public void DigestBindsNormalizedLegacyInputWithoutChangingPartSampleSemantics()
    {
        var input = Service();
        var canonical = input with { Number = "BG/1", Unit = "STK",
            Contents = new("Montage", "Erstfassung", [], [new("2", "15"), new("3.000", "7.5000")]) };
        Assert.Equal(Digest(input), Digest(canonical));
        var parsed = AssemblyCreationIntent.Parse(input);
        Assert.Equal("BG/1", parsed.Number);
        Assert.Equal("STK", parsed.Unit);
        Assert.Equal("Montage", parsed.Name);
        Assert.Equal(new SampleInput("2", "15"), parsed.Contents().Samples![0]);
        Assert.Empty(parsed.Contents().Parts!);
    }

    [Fact]
    public void DigestBindsAllActorScopeRequestAndRevisionFields()
    {
        var input = Kit();
        var original = Digest(input);
        Assert.False(original.AsSpan().SequenceEqual(Digest(input, tenant: Id(21))));
        Assert.False(original.AsSpan().SequenceEqual(Digest(input, actor: Id(21))));
        Assert.False(original.AsSpan().SequenceEqual(Digest(input, member: Id(21))));
        foreach (var other in new[] {
            input with { RequestId = Id(21) },
            input with { NumberSeriesRevision = 4 },
            input with { NumberSeriesRevision = null },
            input with { Number = "BG/1" },
            input with { Kind = "package" },
            input with { Unit = "M" },
            input with { VariantId = Id(22) },
            input with { Contents = input.Contents! with { Name = "Neu" } },
            input with { Contents = input.Contents! with { Reason = "Geändert" } },
            input with { Contents = input.Contents! with { Parts = [new("1.4", Id(5), "STK", null), new("2", null, null, Id(6))] } },
            input with { Contents = input.Contents! with { Parts = [new("1.5", Id(55), "STK", null), new("2", null, null, Id(6))] } },
            input with { Contents = input.Contents! with { Parts = [new("1.5", Id(5), "PK", null), new("2", null, null, Id(6))] } },
            input with { Contents = input.Contents! with { Parts = [new("1.5", Id(5), "STK", null), new("2", null, null, Id(66))] } },
            input with { Contents = input.Contents! with { Parts = [new("2", null, null, Id(6)), new("1.5", Id(5), "STK", null)] } }
        })
            Assert.False(original.AsSpan().SequenceEqual(Digest(other)));
    }

    [Fact]
    public void DigestBindsOrderedServiceSamplesAndDefensivelyCopiesArrays()
    {
        var input = Service();
        var parsed = AssemblyCreationIntent.Parse(input);
        var original = parsed.Digest(Tenant, Actor, Member);
        input.Contents!.Samples![0] = new("3", "7");
        Assert.Equal(original, parsed.Digest(Tenant, Actor, Member));
        Assert.False(original.AsSpan().SequenceEqual(Digest(input)));
        var copy = parsed.Contents();
        copy.Samples![1] = new("100", "3");
        Assert.Equal(original, parsed.Digest(Tenant, Actor, Member));
        Assert.Equal(new SampleInput("3", "7.5"), parsed.Contents().Samples![1]);
        var old = Service();
        Assert.False(Digest(old).AsSpan().SequenceEqual(Digest(old with {
            Contents = old.Contents! with { Samples = [new("3", "7.5"), new("2", "15")] }
        })));
    }

    [Fact]
    public void ExactOriginalVersionAndPinnedContentsRequiredEvenWithMatchingDigest()
    {
        var intent = AssemblyCreationIntent.Parse(Kit());
        var row = new AssemblyRow(Id(10), Id(11), "BG/13", "Set", "kit", "STK", 1, Id(8));
        var child = new AssemblyRow(Id(12), Id(6), "S/1", "Leistung", "service", "STK", 1, null);
        var material = new ProductLink(Id(5), "A/1", "STD", "Aktuelle Bezeichnung", true);
        var view = new AssemblyView(row, "Erstfassung", DateTime.UnixEpoch, AssemblyRules.Rule,
            [new("1.5", material, "STK", null), new("2", null, null, child)], [], null, null);
        // Current retired presentation of an originally valid immutable pin
        // does not change the original creation result.
        Assert.True(intent.MatchesOriginal(view));
        Assert.False(intent.MatchesOriginal(view with { Item = row with { Revision = 2 } }));
        Assert.False(intent.MatchesOriginal(view with { Item = row with { Name = "Andere Fassung" } }));
        Assert.False(intent.MatchesOriginal(view with { Parts = [new("1.6", material, "STK", null), new("2", null, null, child)] }));
        Assert.False(intent.MatchesOriginal(view with { Parts = [new("1.5", material, "STK", null),
            new("2", null, null, child with { EditionId = Id(99) })] }));
    }

    [Fact]
    public void LegacyWithoutRequestDoesNotInventReceiptIdentity()
    {
        var input = Service() with { RequestId = null, NumberSeriesRevision = null };
        var parsed = AssemblyCreationIntent.Parse(input);
        Assert.Null(parsed.RequestId);
        Assert.Null(parsed.NumberSeriesRevision);
        Assert.Throws<ModuleException>(() => parsed.Digest(Tenant, Actor, Member));
    }

    [Fact]
    public void InvalidShapesAndEmptyExplicitIdentityAreRejectedBeforeWrite()
    {
        var sample = Service();
        var kit = Kit();
        foreach (var other in new[] {
            sample with { RequestId = Guid.Empty },
            sample with { NumberSeriesRevision = -1 },
            sample with { Contents = null },
            sample with { Contents = sample.Contents! with { Samples = [] } },
            sample with { Contents = sample.Contents! with { Samples = [new("1", "1.00001")] } },
            sample with { Contents = sample.Contents! with { Parts = [new("1", null, null, Id(5))] } },
            kit with { Contents = kit.Contents! with { Parts = [new("1", Id(5), null, null)] } },
            kit with { Contents = kit.Contents! with { Parts = [new("1", Id(5), "STK", Id(6))] } },
            kit with { Contents = kit.Contents! with { Parts = [new("1", null, "STK", Id(6))] } },
            kit with { Contents = kit.Contents! with { Parts = [new("0", null, null, Id(6))] } }
        })
            Assert.Throws<ModuleException>(() => AssemblyCreationIntent.Parse(other));
        Assert.Throws<ModuleException>(() => AssemblyCreationIntent.Parse(kit).Digest(Guid.Empty, Actor, Member));
    }
}
