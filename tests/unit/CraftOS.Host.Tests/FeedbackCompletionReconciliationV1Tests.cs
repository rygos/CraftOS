using System.Collections.Immutable;
using System.Text;
using Xunit;
using static CraftOS.Integrations.FeedbackSourceV1;
using Csv = CraftOS.Integrations.FeedbackCompletionCsvV1;
using Reconciliation = CraftOS.Integrations.FeedbackCompletionReconciliationV1;

namespace CraftOS.Host.Tests;

public sealed class FeedbackCompletionReconciliationV1Tests
{
    private static readonly Guid Tenant = new("10000000-0000-4000-8000-000000000001");
    private static readonly Guid Company = new("20000000-0000-4000-8000-000000000001");
    private static readonly Guid Connector = new("30000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = new("40000000-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Time = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero).AddTicks(1234567);
    private const string At = "2026-01-02T03:04:05.1234567Z";
    private const string ChangedAt = "2026-01-02T03:04:05.1234568Z";
    private const string Header = "CompletionKind;RecordId;EventId;OccurredAtUtc\n";
    private static Scope Source() => new(Tenant, Company, Connector);
    private static Completion Fact(string record = "R", string evt = "E",
        CompletionKind kind = CompletionKind.OrderCompleted, DateTimeOffset? at = null, Scope? source = null) =>
        new(Contract, new(source ?? Source(), kind, record, evt), at ?? Time);
    private static string Line(string record = "R", string evt = "E",
        string kind = "OrderCompleted", string time = At) => $"{kind};{record};{evt};{time}\n";
    private static byte[] File(params string[] lines) => Encoding.UTF8.GetBytes(Header + string.Concat(lines));
    private static Reconciliation.Result Run(ImmutableArray<Completion?> history, params string[] lines) =>
        Reconciliation.Reconcile(Csv.Profile, Contract, Source(), File(lines), history);

    private static void Denied(Reconciliation.Result result, Reconciliation.Disposition expected)
    {
        Assert.Equal(expected, result.State);
        Assert.Empty(result.Rows);
        Assert.Empty(result.NewFacts);
    }

    private static void States(Reconciliation.Result result, params Reconciliation.Status[] expected) =>
        Assert.Equal(expected, result.Rows.Select(row => row.State).ToArray());

    [Fact]
    public void UnknownHistoryIsNotAnEmptySnapshot()
    {
        Denied(Run(default, Line()), Reconciliation.Disposition.UnknownHistory);
        var knownEmpty = Run([], Line());
        Assert.Equal(Reconciliation.Disposition.NewFacts, knownEmpty.State);
        Assert.Single(knownEmpty.NewFacts);
    }

    [Fact]
    public void NewFactsPreserveFirstSeenExactSourceOrder()
    {
        var result = Run([], Line("Z"), Line("A"), Line("Z"), Line("B"));
        Assert.Equal(Reconciliation.Disposition.NewFacts, result.State);
        States(result, Reconciliation.Status.New, Reconciliation.Status.New, Reconciliation.Status.LocalRepeat, Reconciliation.Status.New);
        Assert.Equal(new[] { "Z", "A", "B" }, result.NewFacts.Select(fact => fact.Identity.RecordId).ToArray());
        Assert.Equal(new[] { 2, 3, 4, 5 }, result.Rows.Select(row => row.Line).ToArray());
    }

    [Fact]
    public void ExactPriorRepeatIsExcludedFromNewFacts()
    {
        var result = Run([Fact()], Line(), Line("New"));
        Assert.Equal(Reconciliation.Disposition.NewFacts, result.State);
        States(result, Reconciliation.Status.PriorRepeat, Reconciliation.Status.New);
        Assert.Equal(Fact("New"), Assert.Single(result.NewFacts));
    }

    [Fact]
    public void OnlyPriorRepeatsProduceCleanNoNewFacts()
    {
        var result = Run([Fact()], Line(), Line());
        Assert.Equal(Reconciliation.Disposition.NoNewFacts, result.State);
        States(result, Reconciliation.Status.PriorRepeat, Reconciliation.Status.PriorRepeat);
        Assert.Empty(result.NewFacts);
    }

    [Fact]
    public void CrossFileExactRepeatAndNewAreComparedAgainstTypedSnapshot()
    {
        var first = Run([], Line("A"), Line("B"));
        var result = Run(first.NewFacts.Select(fact => (Completion?)fact).ToImmutableArray(),
            Line("B"), Line("C"), Line("A"));
        Assert.Equal(Reconciliation.Disposition.NewFacts, result.State);
        States(result, Reconciliation.Status.PriorRepeat, Reconciliation.Status.New, Reconciliation.Status.PriorRepeat);
        Assert.Equal(Fact("C"), Assert.Single(result.NewFacts));
    }

    [Fact]
    public void PriorConflictWithholdsEveryCurrentGroupMemberAndAllNewFacts()
    {
        var result = Run([Fact()], Line(time: ChangedAt), Line("New"), Line(time: ChangedAt));
        Assert.Equal(Reconciliation.Disposition.UnresolvedRows, result.State);
        States(result, Reconciliation.Status.Conflict, Reconciliation.Status.New, Reconciliation.Status.Conflict);
        Assert.Empty(result.NewFacts);
    }

    [Fact]
    public void PriorConflictIsIndependentOfCurrentOrdering()
    {
        var result = Run([Fact(at: Time.AddTicks(1))], Line("New"), Line(), Line());
        Assert.Equal(Reconciliation.Disposition.UnresolvedRows, result.State);
        States(result, Reconciliation.Status.New, Reconciliation.Status.Conflict, Reconciliation.Status.Conflict);
        Assert.Empty(result.NewFacts);
    }

    [Fact]
    public void CurrentConflictRemainsUnresolvedEvenWhenOneMemberMatchesPrior()
    {
        foreach (var lines in new[] {
            new[] { Line(), Line(time: ChangedAt), Line("New") },
            new[] { Line(time: ChangedAt), Line(), Line("New") } })
        {
            var result = Run([Fact()], lines);
            Assert.Equal(Reconciliation.Disposition.UnresolvedRows, result.State);
            States(result, Reconciliation.Status.Conflict, Reconciliation.Status.Conflict, Reconciliation.Status.New);
            Assert.Empty(result.NewFacts);
        }
    }

    [Fact]
    public void InvalidRowWithholdsOtherwiseValidNewFacts()
    {
        var result = Run([], Line(), Line(kind: "Unknown"), Line("New"));
        Assert.Equal(Reconciliation.Disposition.UnresolvedRows, result.State);
        States(result, Reconciliation.Status.New, Reconciliation.Status.Invalid, Reconciliation.Status.New);
        Assert.Equal(Csv.RowError.Kind, result.Rows[1].Error);
        Assert.Empty(result.NewFacts);
    }

    [Fact]
    public void MalformedFileDoesNotExposeAnyRowOrFact()
    {
        var result = Reconciliation.Reconcile(Csv.Profile, Contract, Source(),
            Encoding.UTF8.GetBytes("wrong;header\nR;E\n"), []);
        Denied(result, Reconciliation.Disposition.InvalidFile);
        Assert.Equal(Csv.Failure.InvalidTable, result.FileError);
    }

    [Fact]
    public void UnsupportedProfileAndContractRemainParserFailures()
    {
        var profile = Reconciliation.Reconcile("wrong", Contract, Source(), File(Line()), []);
        Denied(profile, Reconciliation.Disposition.InvalidFile);
        Assert.Equal(Csv.Failure.UnsupportedProfile, profile.FileError);
        var version = Reconciliation.Reconcile(Csv.Profile, "wrong", Source(), File(Line()), []);
        Denied(version, Reconciliation.Disposition.InvalidFile);
        Assert.Equal(Csv.Failure.UnsupportedContract, version.FileError);
    }

    [Fact]
    public void ExactCaseRecordEventAndKindAreSeparateKeys()
    {
        var result = Run([Fact()], Line("r"), Line(evt: "e"), Line("Other"),
            Line(evt: "Other"), Line(kind: "ProjectCompleted"), Line());
        Assert.Equal(Reconciliation.Disposition.NewFacts, result.State);
        States(result, Reconciliation.Status.New, Reconciliation.Status.New, Reconciliation.Status.New,
            Reconciliation.Status.New, Reconciliation.Status.New, Reconciliation.Status.PriorRepeat);
        Assert.Equal(new[] { Fact("r"), Fact(evt: "e"), Fact("Other"), Fact(evt: "Other"), Fact(kind: CompletionKind.ProjectCompleted) },
            result.NewFacts.ToArray());
    }

    [Fact]
    public void AnyForeignTenantCompanyOrConnectorDeniesEntireHistory()
    {
        foreach (var scope in new[] { new Scope(Other, Company, Connector),
            new Scope(Tenant, Other, Connector), new Scope(Tenant, Company, Other) })
            Denied(Run([Fact(), Fact("Foreign", source: scope)], Line()), Reconciliation.Disposition.InvalidHistory);
    }

    [Fact]
    public void MissingSourceOrNullPriorFactDeniesWithoutPreview()
    {
        Denied(Run([Fact(), null], Line()), Reconciliation.Disposition.InvalidHistory);
        Denied(Reconciliation.Reconcile(Csv.Profile, Contract, null, File(Line()), []),
            Reconciliation.Disposition.InvalidHistory);
    }

    [Fact]
    public void DuplicatePriorIdentityEvenExactRepeatIsInvalid()
    {
        Denied(Run([Fact(), Fact()], Line()), Reconciliation.Disposition.InvalidHistory);
        Denied(Run([Fact(), Fact(at: Time.AddTicks(1))], Line()), Reconciliation.Disposition.InvalidHistory);
    }

    [Fact]
    public void PriorBoundIsExactAndNoTruncationIsPermitted()
    {
        var history = Enumerable.Range(0, Reconciliation.MaximumPriorFacts)
            .Select(index => (Completion?)Fact($"P{index:D4}")).ToImmutableArray();
        var result = Run(history, Line("New"));
        Assert.Equal(Reconciliation.Disposition.NewFacts, result.State);
        Assert.Single(result.NewFacts);
        Denied(Run(history.Add(Fact("OverLimit")), Line()), Reconciliation.Disposition.InvalidHistory);
    }

    [Fact]
    public void FileBoundRemainsTheExistingParserBound()
    {
        var lines = Enumerable.Range(0, 200).Select(index => Line($"R{index:D3}")).ToArray();
        Assert.Equal(Enumerable.Range(0, 200).Select(index => Fact($"R{index:D3}")).ToArray(),
            Run([], lines).NewFacts.ToArray());
        var denied = Run([], lines.Append(Line("OverLimit")).ToArray());
        Denied(denied, Reconciliation.Disposition.InvalidFile);
        Assert.Equal(Csv.Failure.RowLimit, denied.FileError);
    }

    [Fact]
    public void ByteAndHistoryInputsCannotAlterCompletedResult()
    {
        var bytes = File(Line("Prior"), Line("New"));
        var history = ImmutableArray.Create<Completion?>(Fact("Prior"));
        var result = Reconciliation.Reconcile(Csv.Profile, Contract, Source(), bytes, history);
        Array.Fill(bytes, (byte)0);
        history = history.SetItem(0, Fact("Changed"));
        Assert.Equal(Reconciliation.Disposition.NewFacts, result.State);
        States(result, Reconciliation.Status.PriorRepeat, Reconciliation.Status.New);
        Assert.Equal(Fact("New"), Assert.Single(result.NewFacts));
        Assert.Equal(Fact("Changed"), Assert.Single(history));
    }

    [Fact]
    public void RowAndResultDiagnosticsDoNotContainOpaqueIdentities()
    {
        var result = Run([], Line("SYNTH-PRIVATE-RECORD", "SYNTH-PRIVATE-EVENT"));
        Assert.Equal("Result", result.ToString());
        Assert.Equal("Row", Assert.Single(result.Rows).ToString());
        Assert.Equal("Completion", Assert.Single(result.NewFacts).ToString());
    }
}
