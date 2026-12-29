using System.Text;
using CraftOS.Integrations;
using Xunit;
using static CraftOS.Integrations.FeedbackSourceV1;
using static CraftOS.Integrations.FeedbackCompletionCsvV1;

namespace CraftOS.Host.Tests;

public sealed class FeedbackCompletionCsvV1Tests
{
    private const string Header = "CompletionKind;RecordId;EventId;OccurredAtUtc";
    private const string At = "2026-01-02T03:04:05.1234567Z";
    private const string AtLater = "2026-01-02T03:04:05.1234568Z";
    private static readonly Guid Tenant = new("10000000-0000-4000-8000-000000000001");
    private static readonly Guid Company = new("20000000-0000-4000-8000-000000000001");
    private static readonly Guid Connector = new("30000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = new("40000000-0000-4000-8000-000000000001");

    private static Scope Source() => new(Tenant, Company, Connector);
    private static string Line(string kind = "OrderCompleted", string record = "REC/001",
        string evt = "EVT:002", string at = At) => $"{kind};{record};{evt};{at}";
    private static byte[] Csv(params string[] rows) => Encoding.UTF8.GetBytes(Header + "\n" + string.Join('\n', rows));
    private static PreviewResult Read(params string[] rows) => Preview(Profile, Contract, Source(), Csv(rows));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExactQuotedOpaqueValuesAndUtcTicksSurviveCsv(bool bom)
    {
        var line = Line(record: "\"é;Σ/009\"", evt: "\"EV\"\"T:002\"");
        var text = (bom ? "\uFEFF" : "") + Header + "\r\n" + line + "\r\n";
        var bytes = Encoding.UTF8.GetBytes(text);
        var original = bytes.ToArray();
        var result = Preview(Profile, Contract, Source(), bytes);
        Assert.Equal(original, bytes);
        Assert.Equal(Failure.None, result.Error);
        var row = Assert.Single(result.Rows);
        Assert.Equal(2, row.Line);
        Assert.Equal(Status.Candidate, row.State);
        var fact = Assert.IsType<Completion>(row.Fact);
        Assert.Equal("é;Σ/009", fact.Identity.RecordId);
        Assert.Equal("EV\"T:002", fact.Identity.EventId);
        Assert.Equal(Source(), fact.Identity.Source);
        Assert.Equal(Contract, fact.Version);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero).AddTicks(1234567),
            fact.OccurredAtUtc);
        Assert.Equal(TimeSpan.Zero, fact.OccurredAtUtc.Offset);

        Array.Clear(bytes);
        Assert.Equal("é;Σ/009", fact.Identity.RecordId);
        Assert.Equal("EV\"T:002", fact.Identity.EventId);
        var collection = Assert.IsAssignableFrom<IList<PreviewRow>>(result.Rows);
        Assert.Throws<NotSupportedException>(() => { collection[0] = row with { State = Status.Conflict }; });
    }

    [Theory]
    [InlineData("OrderCompleted", CompletionKind.OrderCompleted)]
    [InlineData("ProjectCompleted", CompletionKind.ProjectCompleted)]
    [InlineData("InstallationCompleted", CompletionKind.InstallationCompleted)]
    [InlineData("InvoiceCreated", CompletionKind.InvoiceCreated)]
    [InlineData("InvoicePaid", CompletionKind.InvoicePaid)]
    [InlineData("MaintenanceCompleted", CompletionKind.MaintenanceCompleted)]
    [InlineData("ServiceCompleted", CompletionKind.ServiceCompleted)]
    public void ExactDeclaredCompletionNamesMapToTheTypedContract(string name, CompletionKind kind)
    {
        var row = Assert.Single(Read(Line(kind: name)).Rows);
        Assert.Equal(Status.Candidate, row.State);
        Assert.Equal(kind, Assert.IsType<Completion>(row.Fact).Identity.Kind);
    }

    [Theory]
    [InlineData("Ordercompleted")]
    [InlineData("1")]
    [InlineData("Unknown")]
    [InlineData("")]
    public void InvalidKindDoesNotBecomeACompletion(string kind) =>
        AssertInvalid(Read(Line(kind: kind)), RowError.Kind);

    [Theory]
    [InlineData("2026-01-02T03:04:05Z")]
    [InlineData("2026-01-02T03:04:05.123456Z")]
    [InlineData("2026-01-02T03:04:05.12345678Z")]
    [InlineData("2026-01-02T03:04:05.1234567+00:00")]
    [InlineData("2026-01-02T03:04:05.1234567+01:00")]
    [InlineData("2026-01-02T03:04:05.1234567z")]
    [InlineData("2026-02-30T03:04:05.1234567Z")]
    [InlineData("0001-01-01T00:00:00.0000000Z")]
    [InlineData("9999-12-31T23:59:59.9999999Z")]
    [InlineData("")]
    public void NonCanonicalOrSentinelTimeIsRejected(string at) =>
        AssertInvalid(Read(Line(at: at)), RowError.Timestamp);

    [Theory]
    [InlineData("")]
    [InlineData("e\u0301")]
    [InlineData("x\u034fy")]
    [InlineData("x\ue000y")]
    [InlineData("x\u200by")]
    public void InvalidOpaqueIdentityRejectsEitherField(string identity)
    {
        AssertInvalid(Read(Line(record: identity)), RowError.Identity);
        AssertInvalid(Read(Line(evt: identity)), RowError.Identity);
    }

    [Fact]
    public void OpaqueUtf8ByteLimitIsPreservedByTheContract()
    {
        var exact = new string('é', MaxIdBytes / 2);
        var row = Assert.Single(Read(Line(record: exact, evt: exact)).Rows);
        Assert.Equal(Status.Candidate, row.State);
        Assert.Equal(exact, Assert.IsType<Completion>(row.Fact).Identity.RecordId);
        AssertInvalid(Read(Line(record: exact + "é")), RowError.Identity);
        AssertInvalid(Read(Line(evt: new string('a', MaxIdBytes + 1))), RowError.Identity);
    }

    [Theory]
    [InlineData("~source")]
    [InlineData("A~B")]
    [InlineData("~~source")]
    [InlineData("~=source")]
    [InlineData("~+source")]
    public void RawTildeNeverReachesTheExistingEscapeDecoder(string id) =>
        AssertFailed(Read(Line(record: id)), Failure.UnsupportedTilde);

    [Theory]
    [InlineData(" REC")]
    [InlineData("REC ")]
    [InlineData("\"REC\" ")]
    [InlineData(" \"REC\"")]
    [InlineData("\"REC A\"")]
    [InlineData("REC\tA")]
    [InlineData("REC\u00A0A")]
    [InlineData("REC\uFEFFA")]
    public void WhitespaceAndNoninitialBomCannotBeSilentlyDiscarded(string id) =>
        AssertFailed(Read(Line(record: id)), Failure.UnsupportedWhitespace);

    [Theory]
    [InlineData("+formula")]
    [InlineData("-formula")]
    [InlineData("@formula")]
    [InlineData("＋formula")]
    [InlineData("－formula")]
    [InlineData("＠formula")]
    public void FormulaPrefixNotRejectedByBaseParserIsRejectedPerRow(string value)
    {
        AssertInvalid(Read(Line(record: value)), RowError.FormulaPrefix);
        AssertInvalid(Read(Line(evt: "\"" + value + "\"")), RowError.FormulaPrefix);
    }

    [Theory]
    [InlineData("=formula")]
    [InlineData("＝formula")]
    public void ExistingParserRejectsEqualsFormulaForWholeFile(string value)
    {
        AssertFailed(Read(Line(), Line(record: value)), Failure.InvalidTable);
        AssertFailed(Read(Line(), Line(evt: "\"" + value + "\"")), Failure.InvalidTable);
    }

    [Theory]
    [InlineData("CompletionKind;EventId;RecordId;OccurredAtUtc")]
    [InlineData("CompletionKind;RecordId;RecordId;OccurredAtUtc")]
    [InlineData("CompletionKind;RecordId;EventId")]
    [InlineData("CompletionKind;RecordId;EventId;OccurredAtUtc;CompanyId")]
    [InlineData("completionkind;RecordId;EventId;OccurredAtUtc")]
    public void OnlyTheExactOrderedHeadersAreAccepted(string header) =>
        AssertFailed(Preview(Profile, Contract, Source(), Encoding.UTF8.GetBytes(header + "\n" + Line())),
            Failure.InvalidTable);

    [Theory]
    [InlineData("OrderCompleted;REC;EVT")]
    [InlineData("OrderCompleted;REC;EVT;2026-01-02T03:04:05.1234567Z;EXTRA")]
    [InlineData("OrderCompleted;\"unterbrochen;EVT;2026-01-02T03:04:05.1234567Z")]
    [InlineData("OrderCompleted;\"REC\nLINE\";EVT;2026-01-02T03:04:05.1234567Z")]
    [InlineData("")]
    public void StructuralFailureNeverReturnsEarlierValidRows(string line)
    {
        // Empty final physical line is only a terminator. Insert another line
        // after malformed content so a genuine blank row is exercised.
        AssertFailed(Read(Line(), line, Line(record: "LAST")), Failure.InvalidTable);
    }

    [Theory]
    [InlineData("REC\"")]
    [InlineData("RE\"C")]
    [InlineData("\"REC\"suffix")]
    [InlineData("\"REC\"\"")]
    public void QuotesMustOpenFieldsAndCloseBeforeDelimiterOrLineEnd(string malformed)
    {
        var result = Read(Line(), Line(record: malformed), Line(record: "LAST"));
        AssertFailed(result, Failure.InvalidTable);
        Assert.Equal(3, result.ErrorLine);
    }

    [Fact]
    public void StrictUtf8BoundsAndPhysicalRowsFailClosed()
    {
        AssertFailed(Preview(Profile, Contract, Source(), null), Failure.Empty);
        AssertFailed(Preview(Profile, Contract, Source(), []), Failure.Empty);
        AssertFailed(Preview(Profile, Contract, Source(), [0xc0, 0xaf]), Failure.InvalidEncoding);
        AssertFailed(Preview(Profile, Contract, Source(), new byte[TabularFile.MaxBytes + 1]), Failure.ByteLimit);
        // Exact byte budget is not rejected as over-limit, but this content is
        // not a table; the base parser must still reject it.
        AssertFailed(Preview(Profile, Contract, Source(), new byte[TabularFile.MaxBytes]), Failure.InvalidTable);
        var allowed = Read(Enumerable.Range(1, TabularFile.MaxRows)
            .Select(i => Line(record: $"R{i:000}")).ToArray());
        Assert.Equal(TabularFile.MaxRows, allowed.Candidates);
        Assert.Equal(Enumerable.Range(2, TabularFile.MaxRows), allowed.Rows.Select(row => row.Line));
        var exceeded = Read(Enumerable.Range(1, TabularFile.MaxRows + 1)
            .Select(i => Line(record: $"R{i:000}")).ToArray());
        AssertFailed(exceeded, Failure.RowLimit);
        Assert.Equal(TabularFile.MaxRows + 2, exceeded.ErrorLine);
        AssertFailed(Read(Line(record: new string('a', 301))), Failure.InvalidTable);
        AssertFailed(Read(), Failure.InvalidTable);
    }

    [Fact]
    public void UnknownProfileVersionAndScopeNeverFallBack()
    {
        var data = Csv(Line());
        foreach (var profile in new string?[] { null, "csv", "xlsx", "json", "craftos.feedback-completion-csv/2" })
            AssertFailed(Preview(profile, Contract, Source(), data), Failure.UnsupportedProfile);
        foreach (var version in new string?[] { null, "", "craftos.feedback-source/2", "CRAFTOS.feedback-source/1" })
            AssertFailed(Preview(Profile, version, Source(), data), Failure.UnsupportedContract);
        AssertFailed(Preview(Profile, Contract, null, data), Failure.MissingScope);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryMemberOfAnIdentityConflictIsUnresolvedRegardlessOfOrder(bool reversed)
    {
        var conflicting = new[] { Line(), Line(), Line(at: AtLater) };
        if (reversed) Array.Reverse(conflicting);
        var result = Read([.. conflicting, Line(record: "OTHER"), Line(record: "OTHER"),
            Line(evt: "OTHER"), Line(kind: "InvoicePaid"), Line(record: "rec/001"), Line(kind: "unknown")]);
        Assert.Equal(Failure.None, result.Error);
        Assert.Equal(4, result.Candidates);
        Assert.Equal(1, result.Repeats);
        Assert.Equal(3, result.Conflicts);
        Assert.Equal(1, result.Invalid);
        Assert.Equal(Enumerable.Range(2, 9), result.Rows.Select(row => row.Line));
        Assert.All(result.Rows.Take(3), row =>
        {
            Assert.Equal(Status.Conflict, row.State);
            Assert.Null(row.Fact);
        });
        Assert.Equal(Status.Candidate, result.Rows[3].State);
        Assert.Equal(Status.Repeat, result.Rows[4].State);
        Assert.Equal(Relation.Repeat, Classify(result.Rows[3].Fact!, result.Rows[4].Fact!));
        Assert.Null(result.Rows[^1].Fact);
    }

    [Fact]
    public void ScopeDimensionsAndTypedDelimiterIdentityDoNotCollide()
    {
        var bytes = Csv(Line(record: "A:B", evt: "C"), Line(record: "A", evt: "B:C"));
        var result = Preview(Profile, Contract, Source(), bytes);
        Assert.Equal(2, result.Candidates);
        Assert.Equal(Relation.Distinct, Classify(result.Rows[0].Fact!, result.Rows[1].Fact!));
        foreach (var scope in new[] { new Scope(Other, Company, Connector), new Scope(Tenant, Other, Connector),
            new Scope(Tenant, Company, Other) })
        {
            var other = Preview(Profile, Contract, scope, bytes);
            Assert.Equal(scope, Assert.IsType<Completion>(other.Rows[0].Fact).Identity.Source);
            Assert.Equal(Relation.Distinct, Classify(result.Rows[0].Fact!, other.Rows[0].Fact!));
        }
    }

    [Fact]
    public void MockUsesTheSameDeterministicPreviewAndDiagnosticsAreNeutral()
    {
        var first = PreviewSynthetic(Source());
        var second = PreviewSynthetic(Source());
        Assert.Equal(Failure.None, first.Error);
        Assert.Equal(1, first.Candidates);
        Assert.Equal(1, first.Repeats);
        Assert.Equal(2, first.Conflicts);
        Assert.Equal(1, first.Invalid);
        Assert.Equal(first.Rows.ToArray(), second.Rows.ToArray());
        Assert.Equal(nameof(PreviewResult), first.ToString());
        Assert.All(first.Rows, row => Assert.Equal(nameof(PreviewRow), row.ToString()));
        Assert.Equal(nameof(Completion), first.Rows[0].Fact!.ToString());
        AssertFailed(PreviewSynthetic(null), Failure.MissingScope);
    }

    private static void AssertFailed(PreviewResult result, Failure error)
    {
        Assert.Equal(error, result.Error);
        Assert.Empty(result.Rows);
        Assert.Equal(0, result.Candidates + result.Repeats + result.Conflicts + result.Invalid);
        Assert.Equal(nameof(PreviewResult), result.ToString());
    }

    private static void AssertInvalid(PreviewResult result, RowError error)
    {
        Assert.Equal(Failure.None, result.Error);
        var row = Assert.Single(result.Rows);
        Assert.Equal(2, row.Line);
        Assert.Equal(Status.Invalid, row.State);
        Assert.Equal(error, row.Error);
        Assert.Null(row.Fact);
        Assert.Equal(0, result.Candidates);
        Assert.Equal(nameof(PreviewRow), row.ToString());
    }
}
