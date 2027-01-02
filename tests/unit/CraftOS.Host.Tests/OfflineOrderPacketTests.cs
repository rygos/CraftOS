using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CraftOS.FieldService;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class OfflineOrderPacketTests
{
    private static Guid Id(int n) => Guid.Parse($"00000000-0000-4000-8000-{n:D12}");
    private static ImmutableArray<byte> Bytes(string text) => ImmutableArray.CreateRange(Encoding.UTF8.GetBytes(text));
    private static string Hash(ImmutableArray<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes.AsSpan()));
    private static string Text(ImmutableArray<byte> bytes) => Encoding.UTF8.GetString(bytes.AsSpan());
    private static readonly DateTime Now = new(2031, 2, 3, 10, 0, 0, DateTimeKind.Utc);

    private sealed class Fixture
    {
        internal readonly OfflinePacketScope Scope;
        internal readonly OfflinePacketObservation Observed;
        internal readonly OfflinePacketReadEvidence Evidence;
        internal readonly SiteChecklist Checklist;
        internal readonly ChecklistAccess Released;

        internal Fixture(bool team = false)
        {
            Scope = new("https://synthetic.invalid", Id(1), Id(2), Id(3), Id(4), Id(5), Id(6), Id(7),
                2, Id(8), 3, team ? Id(9) : null, Id(10), 7, Id(11), Id(12), 5, Id(13), Id(14), Id(15), Id(16));
            // An unexpired future booking can be downloaded before its start;
            // this preserves the actual mobile order selection semantics.
            Observed = new(Scope, "AU-42", Now.AddMinutes(10), Now.AddHours(3), Now);
            Evidence = new(Scope, 4, true, true, Now.AddHours(2), Now.AddHours(1));
            var version = new ChecklistVersion(Scope.Context, Id(21), 3, Id(22), 2, ChecklistKind.Installation);
            var a = Bytes("Synthetic required document A");
            var b = Bytes("Synthetic required document B");
            SheetVersion first = new(Id(30), Id(31), 1, Hash(a));
            SheetVersion second = new(Id(32), Id(33), 2, Hash(b));
            Checklist = new(version, [new(Id(23), "Inspect", FieldKind.Step, true), new(Id(24), "Note", FieldKind.Text, false)],
                [second, first]); // Required set order is irrelevant; field order is preserved.
            Released = new(version, true, false, [new(version, second, true, true, b), new(version, first, true, true, a)]);
        }

        internal OfflinePacketComposition? Compose(OfflinePacketObservation? observed = null,
            Guid? generation = null, SiteChecklist? checklist = null, ChecklistAccess? released = null,
            OfflinePacketReadEvidence? evidence = null, DateTime? now = null) =>
            OfflineOrderPacket.Compose(observed ?? Observed, generation ?? Id(20), checklist ?? Checklist,
                released ?? Released, evidence ?? Evidence, now ?? Now);
    }

    [Theory]
    [InlineData(false, "24cd9aaf5a8e4b01e18e123f07dad6459c25c3084f9999e2192b132112c2a948")]
    [InlineData(true, "afc8ea0ea5ee0eb75c0ed9e9a083db9612be3a7fc322d1a2806120b07c5ba13b")]
    public void ManifestMatchesIndependentSharedDartGoldenVector(bool team, string digest)
    {
        var f = new Fixture(team);
        var packet = Assert.IsType<OfflinePacketComposition>(f.Compose());
        Assert.Equal(f.Scope, packet.Scope);
        Assert.Equal(Id(20), packet.Generation);
        Assert.Equal(4L, packet.DownloadGrantRevision);
        Assert.Equal(f.Checklist.Version, packet.Checklist);
        Assert.Equal(Now.AddHours(1), packet.ExpiresUtc);
        Assert.Equal("""["CraftOS offline order metadata v1","AU-42","00000000-0000-4000-8000-000000000010",7,3,5,"00000000-0000-4000-8000-000000000013","00000000-0000-4000-8000-000000000014","00000000-0000-4000-8000-000000000015","00000000-0000-4000-8000-000000000016"]""", Text(packet.OrderBytes));
        Assert.Equal("""["CraftOS offline checklist metadata v1","00000000-0000-4000-8000-000000000021",3,"00000000-0000-4000-8000-000000000022",2,1,[["00000000-0000-4000-8000-000000000023","Inspect",1,true],["00000000-0000-4000-8000-000000000024","Note",4,false]],[["00000000-0000-4000-8000-000000000030","00000000-0000-4000-8000-000000000031",1,"4ec187582a9450526a285240a49e9d26613861fa3a2ab0301dade29904d7d08b"],["00000000-0000-4000-8000-000000000032","00000000-0000-4000-8000-000000000033",2,"b189093becb206a49828eaaf4ef0c5d8d6c98903aa616e8ffa6f7f720bead96a"]]]""", Text(packet.ChecklistBytes));
        Assert.Equal(new[] { Id(30), Id(32) }, packet.Documents.Select(d => d.Sheet.DocumentId).ToArray());
        Assert.Equal(new[] { "Synthetic required document A", "Synthetic required document B" },
            packet.Documents.Select(d => Text(d.Bytes)).ToArray());
        Assert.Equal(digest, packet.ManifestDigest);
        Assert.Equal(digest, Hash(packet.CanonicalManifest));
        var canonical = Text(packet.CanonicalManifest);
        if (!team) Assert.Equal("""["CraftOS offline order package v1",["https://synthetic.invalid","00000000-0000-4000-8000-000000000001","00000000-0000-4000-8000-000000000002","00000000-0000-4000-8000-000000000003","00000000-0000-4000-8000-000000000004","00000000-0000-4000-8000-000000000005","00000000-0000-4000-8000-000000000006","00000000-0000-4000-8000-000000000007",2,"00000000-0000-4000-8000-000000000008",3,null,"00000000-0000-4000-8000-000000000010",7,"00000000-0000-4000-8000-000000000011","00000000-0000-4000-8000-000000000012",5,"00000000-0000-4000-8000-000000000013","00000000-0000-4000-8000-000000000014","00000000-0000-4000-8000-000000000015","00000000-0000-4000-8000-000000000016"],["00000000-0000-4000-8000-000000000020",4],["00000000-0000-4000-8000-000000000021",3,"00000000-0000-4000-8000-000000000022",2],[246,"f2b1eae1fefb7f7a3f3e5927f3930e42bf4ed95d21a836f6baef6876d97be7d8"],[541,"151ba20a051aa8cefffa785c24dbe600fb01a6bb2baf58c3a68c417160688006"],["00000000-0000-4000-8000-000000000030","00000000-0000-4000-8000-000000000031",1,29,"4ec187582a9450526a285240a49e9d26613861fa3a2ab0301dade29904d7d08b"],["00000000-0000-4000-8000-000000000032","00000000-0000-4000-8000-000000000033",2,29,"b189093becb206a49828eaaf4ef0c5d8d6c98903aa616e8ffa6f7f720bead96a"]]""", canonical);
        var differentOrder = Assert.IsType<OfflinePacketComposition>(f.Compose(released:
            f.Released with { Sheets = f.Released.Sheets.Reverse().ToImmutableArray(), MayComplete = true }));
        Assert.Equal(digest, differentOrder.ManifestDigest);
        Assert.Equal(canonical, Text(differentOrder.CanonicalManifest));
        // No completion/authorization result; the same release can be purely
        // composed even when checklist completion itself is not permitted.
        Assert.False(f.Released.MayComplete);
    }

    [Fact]
    public void MobileV1BoundaryPreservesEveryFieldAndRequiredDocument()
    {
        var f = new Fixture();
        var fields = Enumerable.Range(100, 100)
            .Select(i => new ChecklistField(Id(i), new string('Ä', 200), FieldKind.Step, true)).ToImmutableArray();
        var list = new SiteChecklist(f.Checklist.Version, fields, f.Checklist.Sheets);

        var packet = Assert.IsType<OfflinePacketComposition>(f.Compose(checklist: list));
        // Same complete V1 bytes as the reopened mobile boundary fixture.
        Assert.Equal("7c778bbe57fd617a173c3e775353dd03f2c0fab886d70527c3a752470fb5517d", Hash(packet.ChecklistBytes));
        Assert.Equal(list.Version, packet.Checklist);
        Assert.Equal(2, packet.Documents.Length);
        foreach (var sheet in f.Released.Sheets)
            Assert.Equal(sheet.Content, packet.Documents.Single(d => d.Sheet == sheet.Sheet).Bytes);
    }

    [Fact]
    public void IncompatibleMobileV1FieldsPreventCompositionWithoutChangingTheChecklist()
    {
        var f = new Fixture();
        var fields = Enumerable.Range(100, 100)
            .Select(i => new ChecklistField(Id(i), "Inspect", FieldKind.Step, true)).ToImmutableArray();
        var title = string.Concat(Enumerable.Repeat("🔧", 100));
        SiteChecklist WithLastTitle(string value) => new(f.Checklist.Version,
            fields.SetItem(99, fields[99] with { Title = value }), f.Checklist.Sheets);

        Assert.NotNull(f.Compose(checklist: WithLastTitle(title)));
        var extra = new SiteChecklist(f.Checklist.Version,
            fields.Add(new(Id(200), "Note", FieldKind.Text, false)), f.Checklist.Sheets);
        Assert.Null(f.Compose(checklist: extra));
        Assert.Equal(101, extra.Fields.Length);
        foreach (var incompatible in new[] { title + "!", " \uFEFF ", "Note\uD800", "\uDC00" })
        {
            var list = WithLastTitle(incompatible);
            Assert.Null(f.Compose(checklist: list));
            Assert.Equal(incompatible, list.Fields[^1].Title);
            Assert.Equal(f.Released.Sheets[0].Content, list.ReadSheet(list.Sheets[0], f.Released));
        }
    }

    [Fact]
    public void ExactAssignmentChecklistAndTrustedGrantScopeAreRequired()
    {
        var f = new Fixture();
        Assert.Null(OfflineOrderPacket.Compose(null, Id(20), f.Checklist, f.Released, f.Evidence, Now));
        Assert.Null(OfflineOrderPacket.Compose(f.Observed, Id(20), null, f.Released, f.Evidence, Now));
        Assert.Null(OfflineOrderPacket.Compose(f.Observed, Id(20), f.Checklist, null, f.Evidence, Now));
        Assert.Null(OfflineOrderPacket.Compose(f.Observed, Id(20), f.Checklist, f.Released, null, Now));
        Assert.Null(f.Compose(generation: Guid.Empty));
        foreach (var other in new[]
        {
            f.Scope with { Origin = "https://foreign.invalid" }, f.Scope with { TenantId = Id(99) },
            f.Scope with { CompanyId = Id(99) }, f.Scope with { BranchId = Id(99) },
            f.Scope with { UserId = Id(99) }, f.Scope with { MembershipId = Id(99) },
            f.Scope with { DeviceId = Id(99) }, f.Scope with { EmployeeId = Id(99) },
            f.Scope with { EmployeeRevision = 3 }, f.Scope with { AppointmentId = Id(99) },
            f.Scope with { AllocationRevision = 4 }, f.Scope with { TeamId = Id(99) },
            f.Scope with { AssignmentId = Id(99) }, f.Scope with { AssignmentRevision = 8 },
            f.Scope with { CustomerId = Id(99) }, f.Scope with { ProjectId = Id(99) },
            f.Scope with { ProjectRevision = 6 }, f.Scope with { TaskId = Id(99) },
            f.Scope with { PackageId = Id(99) }, f.Scope with { OrderId = Id(99) }, f.Scope with { SiteId = Id(99) }
        })
            Assert.Null(f.Compose(evidence: f.Evidence with { Scope = other }));
        Assert.Null(f.Compose(evidence: f.Evidence with { CurrentAssignment = false }));
        Assert.Null(f.Compose(evidence: f.Evidence with { CurrentPersonalDeviceGrant = false }));
        Assert.Null(f.Compose(evidence: f.Evidence with { GrantRevision = OfflineOrderPacket.MaxExactRevision + 1 }));
        foreach (var invalid in new[]
        {
            f.Scope with { Origin = "http://synthetic.invalid" },
            f.Scope with { Origin = "https://synthetic.invalid/" },
            f.Scope with { Origin = "https://synthetic.invalid?private=value" },
            f.Scope with { Origin = "https://account@synthetic.invalid" },
            f.Scope with { DeviceId = Guid.Empty }, f.Scope with { TeamId = Guid.Empty },
            f.Scope with { AssignmentRevision = 0 }, f.Scope with { EmployeeRevision = OfflineOrderPacket.MaxExactRevision + 1 },
            f.Scope with { OrderId = Id(99) }, f.Scope with { SiteId = Id(99) }
        })
            Assert.Null(f.Compose(observed: f.Observed with { Scope = invalid }, evidence: f.Evidence with { Scope = invalid }));
        var wrong = new SiteChecklist(f.Checklist.Version with { Revision = 4 }, f.Checklist.Fields, f.Checklist.Sheets);
        Assert.Null(f.Compose(checklist: wrong));
        Assert.Null(f.Compose(observed: f.Observed with { OrderNumber = " " }));
    }

    [Fact]
    public void FreshExactScopeGenerationAndRevisionChangeManifestIdentity()
    {
        var f = new Fixture();
        var original = Assert.IsType<OfflinePacketComposition>(f.Compose()).ManifestDigest;
        foreach (var next in new[]
        {
            f.Scope with { DeviceId = Id(99) }, f.Scope with { EmployeeId = Id(99) },
            f.Scope with { EmployeeRevision = 3 }, f.Scope with { AppointmentId = Id(99) },
            f.Scope with { AllocationRevision = 4 }, f.Scope with { TeamId = Id(99) },
            f.Scope with { AssignmentId = Id(99) }, f.Scope with { AssignmentRevision = 8 }
        })
        {
            var changed = Assert.IsType<OfflinePacketComposition>(f.Compose(observed: f.Observed with { Scope = next },
                evidence: f.Evidence with { Scope = next }));
            Assert.NotEqual(original, changed.ManifestDigest);
        }
        Assert.NotEqual(original, Assert.IsType<OfflinePacketComposition>(f.Compose(generation: Id(99))).ManifestDigest);
        Assert.NotEqual(original, Assert.IsType<OfflinePacketComposition>(f.Compose(evidence:
            f.Evidence with { GrantRevision = 5 })).ManifestDigest);
        Assert.NotEqual(original, Assert.IsType<OfflinePacketComposition>(f.Compose(observed:
            f.Observed with { OrderNumber = "AU-43" })).ManifestDigest);
    }

    [Fact]
    public void MissingExtraWrongOrAlteredRequiredSheetsNeverCompose()
    {
        var f = new Fixture();
        var a = f.Released.Sheets[0]; var b = f.Released.Sheets[1];
        foreach (var bad in new[]
        {
            f.Released with { Assigned = false },
            f.Released with { Sheets = default },
            f.Released with { Sheets = [a] },
            f.Released with { Sheets = [a,b,a] },
            f.Released with { Sheets = [a,a] },
            f.Released with { Sheets = [a,b with { Released = false }] },
            f.Released with { Sheets = [a,b with { MayRead = false }] },
            f.Released with { Sheets = [a,b with { For = b.For with { TemplateRevision = 3 } }] },
            f.Released with { Sheets = [a,b with { Sheet = b.Sheet with { DocumentId = Id(99) } }] },
            f.Released with { Sheets = [a,b with { Sheet = b.Sheet with { VersionId = Id(99) } }] },
            f.Released with { Sheets = [a,b with { Sheet = b.Sheet with { Version = 3 } }] },
            f.Released with { Sheets = [a,b with { Sheet = b.Sheet with { Digest = new string('a',64) } }] },
            f.Released with { Sheets = [a,b with { Content = Bytes("Synthetic required document X") }] },
            f.Released with { Sheets = [a,b with { Content = default }] }
        })
            Assert.Null(f.Compose(released: bad));
    }

    [Fact]
    public void ExpiryEvidenceIsSeparateExclusiveAndNeverExtendsAnySourceDeadline()
    {
        var f = new Fixture();
        var original = Assert.IsType<OfflinePacketComposition>(f.Compose());
        var shortGrant = Assert.IsType<OfflinePacketComposition>(f.Compose(evidence:
            f.Evidence with { GrantExpiresUtc = Now.AddTicks(1) }));
        Assert.Equal(Now.AddTicks(1), shortGrant.ExpiresUtc);
        Assert.Equal(original.ManifestDigest, shortGrant.ManifestDigest);
        Assert.Null(f.Compose(now: Now.AddTicks(-1)));
        Assert.Null(f.Compose(now: Now.AddHours(1)));
        Assert.Null(f.Compose(now: Now.AddHours(2)));
        Assert.Null(f.Compose(evidence: f.Evidence with { GrantExpiresUtc = Now }));
        Assert.Null(f.Compose(evidence: f.Evidence with { PacketDeadlineUtc = Now }));
        Assert.Null(f.Compose(evidence: f.Evidence with { GrantExpiresUtc = Now.AddHours(721) }));
        Assert.Null(f.Compose(now: DateTime.SpecifyKind(Now, DateTimeKind.Unspecified)));
        Assert.Null(f.Compose(observed: f.Observed with { ObservedAtUtc = DateTime.SpecifyKind(Now, DateTimeKind.Local) }));
        Assert.Null(f.Compose(observed: f.Observed with { BookingStartUtc = f.Observed.BookingEndUtc }));
        var end = Now.AddHours(3);
        var booked = Assert.IsType<OfflinePacketComposition>(f.Compose(evidence:
            f.Evidence with { GrantExpiresUtc = end.AddHours(1), PacketDeadlineUtc = end.AddHours(2) }, now: end.AddTicks(-1)));
        Assert.Equal(end, booked.ExpiresUtc);
        Assert.Null(f.Compose(evidence: f.Evidence with { GrantExpiresUtc = end.AddHours(1),
            PacketDeadlineUtc = end.AddHours(2) }, now: end));
    }

    [Fact]
    public void CountsAndByteQuotasAreCheckedBeforeHashingAndMetadataMustFit()
    {
        var f = new Fixture();
        var a = f.Released.Sheets[0];
        var b = f.Released.Sheets[1];
        Assert.Null(f.Compose(released: f.Released with { Sheets =
            [a,b with { Content = ImmutableArray.CreateRange(new byte[OfflineOrderPacket.MaxDocument + 1]) }] }));
        // Four max-size documents consume the whole total budget, leaving no
        // room for mandatory order/checklist metadata. No fifth may overflow.
        var block = ImmutableArray.CreateRange(new byte[OfflineOrderPacket.MaxDocument]);
        var hash = Hash(block);
        foreach (var count in new[] { 4, 5, 33 })
        {
            var sheets = Enumerable.Range(100, count).Select(i => new SheetVersion(Id(i), Id(i+100), 1, hash)).ToImmutableArray();
            var checklist = new SiteChecklist(f.Checklist.Version, f.Checklist.Fields, sheets);
            var released = new ChecklistAccess(checklist.Version, true, false,
                sheets.Select(s => new SheetRelease(checklist.Version, s, true, true, block)).ToImmutableArray());
            Assert.Null(f.Compose(checklist: checklist, released: released));
        }
        var tooMuchMetadata = new SiteChecklist(f.Checklist.Version,
            Enumerable.Range(100, 1024).Select(i => new ChecklistField(Id(i), new string('X',512), FieldKind.Text, false))
                .ToImmutableArray(), f.Checklist.Sheets);
        Assert.Null(f.Compose(checklist: tooMuchMetadata));
        // A genuine document at its individual limit remains composable.
        var large = a.Sheet with { Digest = hash };
        var validDefinition = new SiteChecklist(f.Checklist.Version, f.Checklist.Fields, [large,b.Sheet]);
        var validRelease = f.Released with { Sheets = [a with { Sheet = large, Content = block },b] };
        Assert.NotNull(f.Compose(checklist: validDefinition, released: validRelease));
    }
}
