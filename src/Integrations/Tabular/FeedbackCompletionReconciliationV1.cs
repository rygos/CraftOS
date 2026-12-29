using System.Collections.Immutable;
using static CraftOS.Integrations.FeedbackSourceV1;
using Csv = CraftOS.Integrations.FeedbackCompletionCsvV1;

namespace CraftOS.Integrations;

// Pure reconciliation against a bounded caller-supplied prior snapshot.
// Neither snapshot nor result proves authority, completeness or persistence.
public static class FeedbackCompletionReconciliationV1
{
    public const int MaximumPriorFacts = 2000;
    public enum Disposition { UnknownHistory, InvalidHistory, InvalidFile, UnresolvedRows, NoNewFacts, NewFacts }
    public enum Status { New, LocalRepeat, PriorRepeat, Conflict, Invalid }

    // New is prospective only. Row reports never carry identity or payload.
    public sealed record Row(int Line, Status State, Csv.RowError Error)
    {
        public override string ToString() => nameof(Row);
    }

    public sealed class Result
    {
        internal Result(Disposition disposition, Csv.Failure fileError, int errorLine,
            ImmutableArray<Row> rows, ImmutableArray<Completion> facts)
        {
            State = disposition;
            FileError = fileError;
            ErrorLine = errorLine;
            Rows = rows;
            NewFacts = facts;
        }

        public Disposition State { get; }
        public Csv.Failure FileError { get; }
        public int ErrorLine { get; }
        public ImmutableArray<Row> Rows { get; }
        // Empty unless every file row and prior fact is valid and consistent.
        // In-process data only, never a durable or authorization receipt.
        public ImmutableArray<Completion> NewFacts { get; }
        public override string ToString() => nameof(Result);
    }

    public static Result Reconcile(string? profile, string? contractVersion, Scope? source,
        byte[]? bytes, ImmutableArray<Completion?> prior)
    {
        // Default means unknown, not an observed empty snapshot. Validate all
        // typed history before exposing any row classification.
        if (prior.IsDefault) return Denied(Disposition.UnknownHistory);
        if (source is null || prior.Length > MaximumPriorFacts) return Denied(Disposition.InvalidHistory);
        var known = new Dictionary<Key, Completion>();
        foreach (var fact in prior)
        {
            if (fact is null || fact.Identity.Source != source ||
                !StringComparer.Ordinal.Equals(fact.Version, Contract) ||
                !known.TryAdd(fact.Identity, fact))
                return Denied(Disposition.InvalidHistory);
        }

        var preview = Csv.Preview(profile, contractVersion, source, bytes);
        if (preview.Error != Csv.Failure.None)
            return new(Disposition.InvalidFile, preview.Error, preview.ErrorLine, [], []);

        var rows = ImmutableArray.CreateBuilder<Row>(preview.Rows.Count);
        var candidates = ImmutableArray.CreateBuilder<Completion>();
        var unresolved = false;
        foreach (var row in preview.Rows)
        {
            Status status;
            if (row.State == Csv.Status.Conflict)
                status = Status.Conflict;
            else if (row.State == Csv.Status.Invalid || row.Fact is not { } fact ||
                fact.Identity.Source != source)
                status = Status.Invalid;
            else if (known.TryGetValue(fact.Identity, out var previous))
                status = Classify(previous, fact) == Relation.Repeat ? Status.PriorRepeat : Status.Conflict;
            else if (row.State == Csv.Status.Repeat)
                status = Status.LocalRepeat;
            else if (row.State == Csv.Status.Candidate)
            {
                status = Status.New;
                candidates.Add(fact);
            }
            else
                status = Status.Invalid;

            unresolved |= status is Status.Conflict or Status.Invalid;
            rows.Add(new(row.Line, status, row.Error));
        }

        // CSV preview examines each entire exact-key group. Prior conflict
        // likewise marks every member, including repetitions, in any order.
        if (unresolved)
            return new(Disposition.UnresolvedRows, Csv.Failure.None, 0, rows.ToImmutable(), []);
        return new(candidates.Count == 0 ? Disposition.NoNewFacts : Disposition.NewFacts,
            Csv.Failure.None, 0, rows.ToImmutable(), candidates.ToImmutable());
    }

    private static Result Denied(Disposition disposition) => new(disposition, Csv.Failure.None, 0, [], []);
}
