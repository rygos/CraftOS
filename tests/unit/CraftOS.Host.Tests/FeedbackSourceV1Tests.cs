using Xunit;
using static CraftOS.Integrations.FeedbackSourceV1;

namespace CraftOS.Host.Tests;

public sealed class FeedbackSourceV1Tests
{
    private static readonly Guid Tenant = new("10000000-0000-4000-8000-000000000001");
    private static readonly Guid Company = new("20000000-0000-4000-8000-000000000001");
    private static readonly Guid Connector = new("30000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = new("40000000-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Occurred = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero).AddTicks(1234567);

    private static Scope Source() => new(Tenant, Company, Connector);

    private static Key Identity(Scope? source = null, CompletionKind kind = CompletionKind.OrderCompleted,
        string record = "REC/001", string evt = "EVT:002") => new(source ?? Source(), kind, record, evt);

    private static Completion CompletionOf(Key? key = null, DateTimeOffset? at = null) =>
        new(Contract, key ?? Identity(), at ?? Occurred);

    [Fact]
    public void ExactTypedIdentityAndTimeArePreserved()
    {
        var fact = CompletionOf();
        Assert.Equal(Contract, fact.Version);
        Assert.Equal(Tenant, fact.Identity.Source.TenantId);
        Assert.Equal(Company, fact.Identity.Source.CompanyId);
        Assert.Equal(Connector, fact.Identity.Source.ConnectorInstanceId);
        Assert.Equal(CompletionKind.OrderCompleted, fact.Identity.Kind);
        Assert.Equal("REC/001", fact.Identity.RecordId);
        Assert.Equal("EVT:002", fact.Identity.EventId);
        Assert.Equal(Occurred.Ticks, fact.OccurredAtUtc.Ticks);
        Assert.Equal(TimeSpan.Zero, fact.OccurredAtUtc.Offset);
    }

    [Theory]
    [InlineData(CompletionKind.OrderCompleted)]
    [InlineData(CompletionKind.ProjectCompleted)]
    [InlineData(CompletionKind.InstallationCompleted)]
    [InlineData(CompletionKind.InvoiceCreated)]
    [InlineData(CompletionKind.InvoicePaid)]
    [InlineData(CompletionKind.MaintenanceCompleted)]
    [InlineData(CompletionKind.ServiceCompleted)]
    public void OnlyDeclaredCompletionKindsCanBeConstructed(CompletionKind kind) =>
        Assert.Equal(kind, CompletionOf(Identity(kind: kind)).Identity.Kind);

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(int.MaxValue)]
    public void UnknownKindsAreRejected(int kind) =>
        Assert.Throws<ArgumentException>(() => Identity(kind: (CompletionKind)kind));

    [Fact]
    public void EmptyScopeAndMissingObjectsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new Scope(Guid.Empty, Company, Connector));
        Assert.Throws<ArgumentException>(() => new Scope(Tenant, Guid.Empty, Connector));
        Assert.Throws<ArgumentException>(() => new Scope(Tenant, Company, Guid.Empty));
        Assert.Throws<ArgumentNullException>(() => new Key(null!, CompletionKind.OrderCompleted, "r", "e"));
        Assert.Throws<ArgumentNullException>(() => new Completion(Contract, null!, Occurred));
        Assert.Throws<ArgumentNullException>(() => Classify(null!, CompletionOf()));
        Assert.Throws<ArgumentNullException>(() => Classify(CompletionOf(), null!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" x")]
    [InlineData("x ")]
    [InlineData("x y")]
    [InlineData("x\ty")]
    [InlineData("x\ny")]
    [InlineData("x\u0000y")]
    [InlineData("x\u007fy")]
    [InlineData("x\u00a0y")]
    [InlineData("x\u200by")]
    [InlineData("x\u202ey")]
    [InlineData("x\ue000y")]
    [InlineData("e\u0301")]
    public void AmbiguousOrEmptyOpaqueIdsAreRejectedForBothFields(string? value) =>
        RejectId(value);

    [Theory]
    [InlineData(0x00AD)]
    [InlineData(0x034F)]
    [InlineData(0x061C)]
    [InlineData(0x115F)]
    [InlineData(0x1160)]
    [InlineData(0x17B4)]
    [InlineData(0x17B5)]
    [InlineData(0x180B)]
    [InlineData(0x180F)]
    [InlineData(0x200B)]
    [InlineData(0x200F)]
    [InlineData(0x202A)]
    [InlineData(0x202E)]
    [InlineData(0x2060)]
    [InlineData(0x206F)]
    [InlineData(0x3164)]
    [InlineData(0xFE00)]
    [InlineData(0xFE0F)]
    [InlineData(0xFEFF)]
    [InlineData(0xFFA0)]
    [InlineData(0xFFF0)]
    [InlineData(0xFFF8)]
    [InlineData(0x1BCA0)]
    [InlineData(0x1BCA3)]
    [InlineData(0x1D173)]
    [InlineData(0x1D17A)]
    [InlineData(0xE0000)]
    [InlineData(0xE0FFF)]
    [InlineData(0xE0100)]
    [InlineData(0xE01EF)]
    public void PinnedDefaultIgnorableScalarsAreRejectedForBothFields(int scalar) =>
        RejectId("x" + char.ConvertFromUtf32(scalar) + "y");

    [Theory]
    [InlineData(0x034E)]
    [InlineData(0x0350)]
    [InlineData(0x115E)]
    [InlineData(0x1161)]
    [InlineData(0x180A)]
    [InlineData(0x1810)]
    [InlineData(0xFE10)]
    public void AssignedNfcScalarsOutsideDefaultIgnorableBoundariesRemainExact(int scalar)
    {
        var id = "x" + char.ConvertFromUtf32(scalar) + "y";
        var key = new Key(Source(), CompletionKind.OrderCompleted, id, id);
        Assert.Equal(id, key.RecordId);
        Assert.Equal(id, key.EventId);
    }

    [Fact]
    public void InvalidUtf16AndByteLimitAreRejectedForBothFields()
    {
        RejectId(new string((char)0xd800, 1));
        RejectId(new string((char)0xdc00, 1));
        RejectId(new string('a', MaxIdBytes + 1));
        RejectId(new string('é', MaxIdBytes / 2 + 1));
        RejectId(string.Concat(Enumerable.Repeat("\U0001F680", MaxIdBytes / 4 + 1)));
    }

    [Fact]
    public void ExactUtf8LimitsAndUnicodeAreAcceptedWithoutRewriting()
    {
        foreach (var id in new[] { "é:Σ/009", new string('A', MaxIdBytes), new string('é', MaxIdBytes / 2),
                     string.Concat(Enumerable.Repeat("\U0001F680", MaxIdBytes / 4)) })
        {
            var key = new Key(Source(), CompletionKind.OrderCompleted, id, id);
            Assert.Equal(id, key.RecordId);
            Assert.Equal(id, key.EventId);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("craftos.feedback-source/0")]
    [InlineData("craftos.feedback-source/2")]
    [InlineData("craftos.feedback-source/01")]
    [InlineData("CRAFTOS.feedback-source/1")]
    [InlineData("craftos.feedback-source/1 ")]
    public void VersionIsExactAndNotNegotiatedSilently(string? version) =>
        Assert.Throws<ArgumentException>(() => new Completion(version, Identity(), Occurred));

    [Fact]
    public void TimeMustBeExplicitUtcAndNotASentinel()
    {
        Assert.Throws<ArgumentException>(() => CompletionOf(at: DateTimeOffset.MinValue));
        Assert.Throws<ArgumentException>(() => CompletionOf(at: DateTimeOffset.MaxValue));
        Assert.Throws<ArgumentException>(() => CompletionOf(at: Occurred.ToOffset(TimeSpan.FromHours(1))));
        Assert.Throws<ArgumentException>(() => CompletionOf(at: Occurred.ToOffset(TimeSpan.FromHours(-1))));
    }

    [Fact]
    public void SameIdentityAndContentAreARepeatButAnyTimeChangeIsAConflict()
    {
        var first = CompletionOf();
        var copy = CompletionOf();
        Assert.NotSame(first, copy);
        Assert.Equal(first, copy);
        Assert.Equal(Relation.Repeat, Classify(first, copy));
        Assert.Equal(Relation.Repeat, Classify(copy, first));
        var amended = CompletionOf(at: Occurred.AddTicks(1));
        Assert.Equal(Relation.Conflict, Classify(first, amended));
        Assert.Equal(Relation.Conflict, Classify(amended, first));
    }

    [Fact]
    public void EveryIdentityDimensionSeparatesFactsEvenAtTheSameTime()
    {
        var first = CompletionOf();
        foreach (var key in new[]
        {
            Identity(new Scope(Other, Company, Connector)),
            Identity(new Scope(Tenant, Other, Connector)),
            Identity(new Scope(Tenant, Company, Other)),
            Identity(kind: CompletionKind.ProjectCompleted),
            Identity(record: "REC/002"),
            Identity(evt: "EVT:003"),
            Identity(record: "rec/001"),
            Identity(evt: "evt:002"),
            Identity(record: "EVT:002", evt: "REC/001")
        })
        {
            var other = CompletionOf(key);
            Assert.Equal(Relation.Distinct, Classify(first, other));
            Assert.Equal(Relation.Distinct, Classify(other, first));
        }
    }

    [Fact]
    public void InvoiceCreationAndPaymentWithTheSameIdsDoNotCollide() =>
        Assert.Equal(Relation.Distinct, Classify(CompletionOf(Identity(kind: CompletionKind.InvoiceCreated)),
            CompletionOf(Identity(kind: CompletionKind.InvoicePaid))));

    [Fact]
    public void TypedKeysDoNotCollideWhenTheOpaqueValuesContainDelimiters()
    {
        var first = CompletionOf(Identity(record: "RE:C", evt: "E"));
        var second = CompletionOf(Identity(record: "RE", evt: "C:E"));
        Assert.Equal(Relation.Distinct, Classify(first, second));
    }

    [Fact]
    public void DiagnosticsDoNotEchoOpaqueIdsOrScope()
    {
        var fact = CompletionOf();
        Assert.Equal(nameof(Completion), fact.ToString());
        Assert.Equal(nameof(Key), fact.Identity.ToString());
        Assert.Equal(nameof(Scope), fact.Identity.Source.ToString());
        var invalid = Assert.Throws<ArgumentException>(() => Identity(record: "synthetic bad reference"));
        Assert.DoesNotContain("synthetic", invalid.Message, StringComparison.Ordinal);
    }

    private static void RejectId(string? value)
    {
        var record = Assert.Throws<ArgumentException>(() =>
            new Key(Source(), CompletionKind.OrderCompleted, value, "e"));
        var evt = Assert.Throws<ArgumentException>(() =>
            new Key(Source(), CompletionKind.OrderCompleted, "r", value));
        Assert.Equal("recordId", record.ParamName);
        Assert.Equal("eventId", evt.ParamName);
    }
}
