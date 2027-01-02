using System.Collections.Immutable;

namespace CraftOS.FieldService;

// Internal preparation only. A future adapter must establish the actual project,
// site, personal assignment, day and diary head under the existing authority.
// Neither this scope nor a candidate is a permission, an offline receipt or a
// stored, submitted, accepted or signed report.
internal readonly record struct DiaryDayScope(ReportAssignment Assignment, DateOnly Day,
    DateTime StartUtc, DateTime EndUtc)
{
    internal static bool TryBerlinWindow(DateOnly day, out DateTime startUtc, out DateTime endUtc)
    {
        startUtc = endUtc = default;
        // Same date range and Berlin midnight convention as WorkingTimeDay /
        // OwnWorkDay. This does not introduce a TimeTracking dependency.
        if (day.Year is < 2000 or > 2199) return false;
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
            var start = TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), zone);
            var end = TimeZoneInfo.ConvertTimeToUtc(day.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);
            if (start >= end) return false;
            startUtc = start;
            endUtc = end;
            return true;
        }
        catch (TimeZoneNotFoundException) { return false; }
        catch (InvalidTimeZoneException) { return false; }
        catch (ArgumentException) { return false; }
    }

    internal bool Valid => Assignment.Valid && StartUtc.Kind == DateTimeKind.Utc &&
        EndUtc.Kind == DateTimeKind.Utc && TryBerlinWindow(Day, out var start, out var end) &&
        StartUtc == start && EndUtc == end;

    internal bool Follows(DiaryDayScope prior) =>
        Day == prior.Day && StartUtc == prior.StartUtc && EndUtc == prior.EndUtc &&
        Assignment.Follows(prior.Assignment);
}

internal readonly record struct DiaryHead(Guid Id, long Revision, string? Digest)
{
    internal bool Valid => Id != Guid.Empty && Revision >= 0 &&
        (Revision == 0 ? Digest is null : ReportDigest.Valid(Digest));
}

internal readonly record struct DiaryObstruction(Guid Id, DateTime StartUtc, DateTime EndUtc,
    string Cause, string Impact);

// A manual statement tied to this exact edit, never a verified measurement.
internal sealed record ManualDiaryWeather(DiaryHead Expected, DiaryDayScope Scope,
    DateTime ObservedUtc, string Description)
{
    internal bool Matches(DiaryDraft draft) =>
        Expected == draft.Expected && Scope.Valid && Scope == draft.Scope &&
        ObservedUtc.Kind == DateTimeKind.Utc && Scope.StartUtc <= ObservedUtc && ObservedUtc < Scope.EndUtc &&
        ReportDigest.Text(Description, 512) &&
        // Dart trim also treats BOM as whitespace. Keep the original text for the digest.
        Description.Any(c => c != '\uFEFF' && !char.IsWhiteSpace(c));
}

internal sealed record DiaryDraft(DiaryHead Expected, DiaryDayScope Scope, string Summary,
    ImmutableArray<DiaryObstruction> Obstructions, ManualDiaryWeather? Observation = null);

// Independently resolved facts for this exact attempt, never a draft echo.
// The future adapter is responsible for current authority and persistence;
// this model deliberately defines no new authorization or lookup path.
internal sealed record DiaryPreparationBasis(DiaryHead Head, DiaryDayScope Scope);

internal enum DiaryWeather { Unknown = 0, ManualUnconfirmed = 1 }
internal enum DiaryStatus { Blocked, Conflict, Invalid, Incomplete, Provisional }
internal sealed record DiaryPreparation(DiaryStatus Status, ConstructionDiary? Candidate = null);

// Immutable candidate and history. No duration is credited, summed, priced,
// or inferred; overlapping observations may be separate actual obstructions.
internal sealed class DiaryDayVersion
{
    internal DiaryHead Head { get; }
    internal string? PreviousDigest { get; }
    internal DiaryDayScope Scope { get; }
    internal string Summary { get; }
    internal ImmutableArray<DiaryObstruction> Obstructions { get; }
    internal ManualDiaryWeather? Observation { get; }
    internal DiaryWeather Weather => Observation is null ? DiaryWeather.Unknown : DiaryWeather.ManualUnconfirmed;

    internal DiaryDayVersion(DiaryDraft draft)
    {
        var previous = draft.Expected.Digest;
        PreviousDigest = previous;
        Scope = draft.Scope;
        Summary = draft.Summary;
        Observation = draft.Observation is { } manual && manual.Matches(draft) ? manual : null;
        Obstructions = [.. draft.Obstructions.OrderBy(o => o.StartUtc)
            .ThenBy(o => o.EndUtc).ThenBy(o => o.Id)];
        var revision = checked(draft.Expected.Revision + 1);
        var digest = ReportDigest.Hash(writer =>
        {
            writer.Write("CraftOS construction diary day v1");
            ReportDigest.Id(writer, draft.Expected.Id);
            writer.Write(revision);
            writer.Write(previous is not null);
            if (previous is not null) writer.Write(previous);
            ReportDigest.Assignment(writer, Scope.Assignment);
            writer.Write(Scope.Day.DayNumber);
            writer.Write(Scope.StartUtc.Ticks);
            writer.Write(Scope.EndUtc.Ticks);
            writer.Write(Summary);
            // Preserve every v1 byte for Unknown. Scope (including SiteId)
            // and the predecessor are already part of this revision.
            writer.Write((int)Weather);
            if (Observation is { } weather)
            {
                writer.Write(weather.ObservedUtc.Ticks);
                writer.Write(weather.Description);
            }
            writer.Write(Obstructions.Length);
            foreach (var obstruction in Obstructions)
            {
                ReportDigest.Id(writer, obstruction.Id);
                writer.Write(obstruction.StartUtc.Ticks);
                writer.Write(obstruction.EndUtc.Ticks);
                writer.Write(obstruction.Cause);
                writer.Write(obstruction.Impact);
            }
        });
        Head = new(draft.Expected.Id, revision, digest);
    }
}

internal sealed class ConstructionDiary
{
    private const int MaxObstructions = 64;
    internal Guid Id { get; }
    internal ImmutableArray<DiaryDayVersion> History { get; }
    internal DiaryDayVersion? Latest => History.IsEmpty ? null : History[^1];
    internal DiaryHead Head => Latest?.Head ?? new(Id, 0, null);

    internal ConstructionDiary(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("Ungültige Bautagebuchreferenz.", nameof(id));
        Id = id;
        History = [];
    }

    private ConstructionDiary(ConstructionDiary previous, DiaryDayVersion version)
    {
        Id = previous.Id;
        History = previous.History.Add(version);
    }

    internal DiaryPreparation Prepare(DiaryDraft? draft, DiaryPreparationBasis? current)
    {
        if (current is null || !current.Scope.Valid || !current.Head.Valid || current.Head.Id != Id)
            return new(DiaryStatus.Blocked);
        if (draft is null || !draft.Expected.Valid || !draft.Scope.Valid)
            return new(DiaryStatus.Invalid);
        if (draft.Scope != current.Scope || draft.Expected.Id != Id)
            return new(DiaryStatus.Blocked);
        if (current.Head != Head || draft.Expected != Head || Head.Revision == long.MaxValue ||
            (Latest is { } prior && !draft.Scope.Follows(prior.Scope)))
            return new(DiaryStatus.Conflict);
        if (string.IsNullOrWhiteSpace(draft.Summary) || draft.Obstructions.IsDefault)
            return new(DiaryStatus.Incomplete);
        if (!ReportDigest.Text(draft.Summary, 4096) || draft.Obstructions.Length > MaxObstructions ||
            draft.Obstructions.Any(o => !Valid(o, draft.Scope)) ||
            draft.Obstructions.DistinctBy(o => o.Id).Count() != draft.Obstructions.Length)
            return new(DiaryStatus.Invalid);
        return new(DiaryStatus.Provisional, new ConstructionDiary(this, new DiaryDayVersion(draft)));
    }

    private static bool Valid(DiaryObstruction value, DiaryDayScope day) =>
        value.Id != Guid.Empty && value.StartUtc.Kind == DateTimeKind.Utc &&
        value.EndUtc.Kind == DateTimeKind.Utc && value.StartUtc < value.EndUtc &&
        day.StartUtc <= value.StartUtc && value.EndUtc <= day.EndUtc &&
        ReportDigest.Text(value.Cause, 512) && ReportDigest.Text(value.Impact, 1024);
}
