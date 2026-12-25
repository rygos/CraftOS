using System.Collections.Immutable;
using System.Reflection;
using CraftOS.Integrations;
using static CraftOS.Integrations.FeedbackSourceV1;
using Csv = CraftOS.Integrations.FeedbackCompletionCsvV1;
using Preview = CraftOS.Integrations.FeedbackCompletionReconciliationV1;

// Standalone synthetic lab probe, not a product import or source authority.
internal static class Program
{
    private static readonly Scope Source = new(
        new("10000000-0000-4000-8000-000000000001"),
        new("20000000-0000-4000-8000-000000000001"),
        new("30000000-0000-4000-8000-000000000001"));
    private static readonly DateTimeOffset At = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero).AddTicks(1234567);

    private static Completion Fact(string record, string evt, CompletionKind kind = CompletionKind.OrderCompleted) =>
        new(Contract, new(Source, kind, record, evt), At);

    private static void Require(bool expected)
    {
        if (!expected) throw new InvalidOperationException();
    }

    private static byte[] Embedded(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("FeedbackPreview." + name + ".csv")
            ?? throw new InvalidOperationException();
        Require(stream.Length is > 0 and <= TabularFile.MaxBytes);
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        Require(stream.ReadByte() == -1);
        return bytes;
    }

    private static Preview.Result Read(string name, ImmutableArray<Completion?> prior) =>
        Preview.Reconcile(Csv.Profile, Contract, Source, Embedded(name), prior);

    private static void Check(Preview.Result result, Preview.Disposition expected, params Preview.Status[] states)
    {
        Require(result.State == expected && result.FileError == Csv.Failure.None && result.ErrorLine == 0 &&
            result.Rows.Select(row => row.State).SequenceEqual(states) &&
            result.Rows.Select(row => row.Line).SequenceEqual(Enumerable.Range(2, states.Length)));
    }

    private static int Main(string[] args)
    {
        if (args.Length != 0)
        {
            Console.Error.WriteLine("Diese synthetische Vorschau akzeptiert keine Eingaben.");
            return 2;
        }
        try
        {
            var a = Fact("SYNTH-01", "SYNTH-A");
            var b = Fact("SYNTH-02", "SYNTH-B", CompletionKind.ProjectCompleted);
            var c = Fact("SYNTH-03", "SYNTH-C", CompletionKind.ServiceCompleted);
            var prior = Read("prior", []);
            Check(prior, Preview.Disposition.NewFacts, Preview.Status.New, Preview.Status.New);
            Require(prior.NewFacts.SequenceEqual(new[] { a, b }));
            // Carry exactly the typed result into another in-memory preview;
            // it is not a real or durable record of any provider.
            var snapshot = prior.NewFacts.Select(fact => (Completion?)fact).ToImmutableArray();
            var clean = Read("clean", snapshot);
            Check(clean, Preview.Disposition.NewFacts, Preview.Status.PriorRepeat, Preview.Status.New,
                Preview.Status.LocalRepeat, Preview.Status.PriorRepeat);
            Require(clean.NewFacts.SequenceEqual(new[] { c }));
            var repeats = Read("repeats", snapshot);
            Check(repeats, Preview.Disposition.NoNewFacts, Preview.Status.PriorRepeat, Preview.Status.PriorRepeat);
            Require(repeats.NewFacts.IsEmpty);
            var conflict = Read("conflict", snapshot);
            Check(conflict, Preview.Disposition.UnresolvedRows, Preview.Status.Conflict, Preview.Status.New, Preview.Status.Conflict);
            Require(conflict.NewFacts.IsEmpty);
            var invalid = Read("invalid", snapshot);
            Check(invalid, Preview.Disposition.UnresolvedRows, Preview.Status.Invalid, Preview.Status.New);
            Require(invalid.Rows[0].Error == Csv.RowError.Kind && invalid.NewFacts.IsEmpty);

            // Fixed, redacted output only after all exact assertions pass.
            Console.WriteLine("Synthetische Feedback-Vorschau (kein Import)");
            Console.WriteLine("Ausgangsdatei: 2 neue Vorschau-Fakten.");
            Console.WriteLine("Folgedatei: 1 neu, 1 dateiinterne und 2 bekannte Wiederholungen.");
            Console.WriteLine("Nur Wiederholungen: 0 neue, 2 bekannte Wiederholungen.");
            Console.WriteLine("Konfliktdatei: 2 Konfliktzeilen, 0 Vorschau-Fakten.");
            Console.WriteLine("Ungültige Datei: 1 ungültige Zeile, 0 Vorschau-Fakten.");
            Console.WriteLine("Keine Daten gespeichert oder übertragen.");
            return 0;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("Synthetische Vorschau fehlgeschlagen.");
            return 1;
        }
    }
}
