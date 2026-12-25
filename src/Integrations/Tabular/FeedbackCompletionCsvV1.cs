using System.Globalization;
using System.Text;
using static CraftOS.Integrations.FeedbackSourceV1;

namespace CraftOS.Integrations;

// Pure preview for a deliberately narrow unescaped, semicolon-delimited CSV profile.
// The scope is supplied by the caller and does not prove access. No file or network IO.
public static class FeedbackCompletionCsvV1
{
    public const string Profile = "craftos.feedback-completion-csv/1";
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly string[] Headers = ["CompletionKind", "RecordId", "EventId", "OccurredAtUtc"];

    public enum Failure
    {
        None, UnsupportedProfile, UnsupportedContract, MissingScope, Empty, ByteLimit,
        RowLimit, InvalidEncoding, UnsupportedTilde, UnsupportedWhitespace, InvalidTable
    }

    public enum Status { Candidate, Repeat, Conflict, Invalid }
    public enum RowError { None, FormulaPrefix, Kind, Timestamp, Identity }

    // Only successful candidates/repeats expose the immutable typed value to the
    // internal caller. Do not treat this value as a grant or a committed operation.
    public sealed record PreviewRow(int Line, Status State, RowError Error, Completion? Fact)
    {
        public override string ToString() => nameof(PreviewRow);
    }

    public sealed class PreviewResult
    {
        internal PreviewResult(Failure failure, int line, IEnumerable<PreviewRow> rows)
        {
            Error = failure;
            ErrorLine = line;
            Rows = Array.AsReadOnly(rows.ToArray());
        }

        public Failure Error { get; }
        public int ErrorLine { get; }
        public IReadOnlyList<PreviewRow> Rows { get; }
        public int Candidates => Rows.Count(row => row.State == Status.Candidate);
        public int Repeats => Rows.Count(row => row.State == Status.Repeat);
        public int Conflicts => Rows.Count(row => row.State == Status.Conflict);
        public int Invalid => Rows.Count(row => row.State == Status.Invalid);
        public override string ToString() => nameof(PreviewResult);
    }

    public static PreviewResult Preview(string? profile, string? contractVersion, Scope? source, byte[]? bytes)
    {
        if (!StringComparer.Ordinal.Equals(profile, Profile)) return Failed(Failure.UnsupportedProfile);
        if (!StringComparer.Ordinal.Equals(contractVersion, Contract)) return Failed(Failure.UnsupportedContract);
        if (source is null) return Failed(Failure.MissingScope);
        if (bytes is null || bytes.Length == 0) return Failed(Failure.Empty);
        if (bytes.Length > TabularFile.MaxBytes) return Failed(Failure.ByteLimit);

        // Both validations and parser consume the same bounded snapshot.
        var snapshot = bytes.ToArray();
        string text;
        try { text = StrictUtf8.GetString(snapshot); }
        catch (DecoderFallbackException) { return Failed(Failure.InvalidEncoding); }

        // TabularFile's established CSV round-trip decodes a tilde prefix.
        // This profile does not adopt that encoding: reject every raw tilde,
        // including a legitimate identifier, instead of silently changing it.
        if (text.Contains('~')) return Failed(Failure.UnsupportedTilde);
        // All four V1 fields are whitespace-free. Reject padding outside quoted
        // fields as well, so the existing CSV parser cannot discard such padding.
        // Only the optional initial UTF-8 BOM and physical CR/LF separators
        // are accepted; no blank-line or multiline-field interpretation.
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\uFEFF' && i == 0) continue;
            if (c == '\uFEFF' || char.IsWhiteSpace(c) && c is not ('\r' or '\n'))
                return Failed(Failure.UnsupportedWhitespace);
        }
        using (var reader = new StringReader(text))
        {
            var lines = 0;
            while (reader.ReadLine() is { } line)
            {
                if (++lines > TabularFile.MaxRows + 1)
                    return Failed(Failure.RowLimit, lines);
                var content = line.AsSpan();
                if (lines == 1 && !content.IsEmpty && content[0] == '\uFEFF')
                    content = content[1..];
                if (!HasExactQuoteBoundaries(content))
                    return Failed(Failure.InvalidTable, lines);
            }
        }

        string[][] cells;
        try { cells = TabularFile.Read("csv", Headers, snapshot); }
        catch (TableException exception) { return Failed(Failure.InvalidTable, exception.Row); }
        var rows = new PreviewRow[cells.Length];
        var groups = new Dictionary<Key, List<int>>();
        for (var i = 0; i < cells.Length; i++)
        {
            var fields = cells[i];
            var line = i + 2;
            if (fields.Any(FormulaPrefix))
            {
                rows[i] = InvalidRow(line, RowError.FormulaPrefix);
                continue;
            }
            var kind = ParseKind(fields[0]);
            if (kind is null)
            {
                rows[i] = InvalidRow(line, RowError.Kind);
                continue;
            }
            if (!DateTimeOffset.TryParseExact(fields[3], TimeFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var time) ||
                time.Offset != TimeSpan.Zero || time == DateTimeOffset.MinValue || time == DateTimeOffset.MaxValue ||
                !StringComparer.Ordinal.Equals(fields[3], time.ToString(TimeFormat, CultureInfo.InvariantCulture)))
            {
                rows[i] = InvalidRow(line, RowError.Timestamp);
                continue;
            }
            Completion completion;
            try { completion = new Completion(contractVersion, new Key(source, kind.Value, fields[1], fields[2]), time); }
            catch (ArgumentException)
            {
                rows[i] = InvalidRow(line, RowError.Identity);
                continue;
            }
            rows[i] = new PreviewRow(line, Status.Candidate, RowError.None, completion);
            if (!groups.TryGetValue(completion.Identity, out var indices))
            {
                indices = [];
                groups.Add(completion.Identity, indices);
            }
            indices.Add(i);
        }

        foreach (var indices in groups.Values)
        {
            var first = rows[indices[0]].Fact!;
            var conflict = indices.Any(index => Classify(first, rows[index].Fact!) != Relation.Repeat);
            if (conflict)
            {
                // All members of a conflicting identity remain unresolved;
                // do not present any of them as a winning candidate.
                foreach (var index in indices)
                    rows[index] = rows[index] with { State = Status.Conflict, Fact = null };
            }
            else
            {
                foreach (var index in indices.Skip(1))
                    rows[index] = rows[index] with { State = Status.Repeat };
            }
        }
        return new PreviewResult(Failure.None, 0, rows);
    }

    // Deterministic test-only mock source; deliberately no I/O, clock, account, or
    // random data. It shares the exact profile and parsing/classification path.
    public static PreviewResult PreviewSynthetic(Scope? source) =>
        Preview(Profile, Contract, source, StrictUtf8.GetBytes(
            "CompletionKind;RecordId;EventId;OccurredAtUtc\n" +
            "OrderCompleted;SYNTH-01;SYNTH-A;2026-01-02T03:04:05.1234567Z\n" +
            "OrderCompleted;SYNTH-01;SYNTH-A;2026-01-02T03:04:05.1234567Z\n" +
            "ProjectCompleted;SYNTH-02;SYNTH-B;2026-01-02T03:04:05.1234567Z\n" +
            "ProjectCompleted;SYNTH-02;SYNTH-B;2026-01-02T03:04:05.1234568Z\n" +
            "Unknown;SYNTH-03;SYNTH-C;2026-01-02T03:04:05.1234567Z\n"));

    private static PreviewResult Failed(Failure failure, int line = 0) => new(failure, line, []);
    private static PreviewRow InvalidRow(int line, RowError error) => new(line, Status.Invalid, error, null);

    // Validate quote boundaries only. TabularFile remains the sole parser of
    // values; this guard neither unescapes data nor constructs cells.
    private enum QuoteState { FieldStart, Unquoted, Quoted, ClosedQuote }

    private static bool HasExactQuoteBoundaries(ReadOnlySpan<char> line)
    {
        if (line.Length is 0 or > 8192) return false;
        var state = QuoteState.FieldStart;
        foreach (var character in line)
        {
            switch (state)
            {
                case QuoteState.FieldStart:
                    state = character switch
                    {
                        '"' => QuoteState.Quoted,
                        ';' => QuoteState.FieldStart,
                        _ => QuoteState.Unquoted
                    };
                    break;
                case QuoteState.Unquoted:
                    if (character == '"') return false;
                    if (character == ';') state = QuoteState.FieldStart;
                    break;
                case QuoteState.Quoted:
                    if (character == '"') state = QuoteState.ClosedQuote;
                    break;
                case QuoteState.ClosedQuote:
                    // A second quote is the escaped quote within a quoted field;
                    // a semicolon closes the field. Nothing else may follow.
                    if (character == '"') state = QuoteState.Quoted;
                    else if (character == ';') state = QuoteState.FieldStart;
                    else return false;
                    break;
            }
        }
        return state != QuoteState.Quoted;
    }

    private static bool FormulaPrefix(string value) =>
        value.Length != 0 && "=+-@＝＋－＠".Contains(value[0]);

    private static CompletionKind? ParseKind(string value) => value switch
    {
        "OrderCompleted" => CompletionKind.OrderCompleted,
        "ProjectCompleted" => CompletionKind.ProjectCompleted,
        "InstallationCompleted" => CompletionKind.InstallationCompleted,
        "InvoiceCreated" => CompletionKind.InvoiceCreated,
        "InvoicePaid" => CompletionKind.InvoicePaid,
        "MaintenanceCompleted" => CompletionKind.MaintenanceCompleted,
        "ServiceCompleted" => CompletionKind.ServiceCompleted,
        _ => null
    };
}
