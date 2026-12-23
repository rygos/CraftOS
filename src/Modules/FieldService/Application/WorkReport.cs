using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace CraftOS.FieldService;

// Future host adapter constructs this only from authorized mobile assignment,
// active personnel and project plan. The order register has no separate mutable revision.
internal readonly record struct ReportAssignment(WorkContext Context, Guid EmployeeId, long EmployeeRevision,
    Guid AppointmentId, Guid AssignmentId, long AssignmentRevision, long AllocationRevision, Guid? TeamId)
{
    internal bool Valid => Context.Valid && EmployeeId != Guid.Empty && EmployeeRevision > 0 &&
        AppointmentId != Guid.Empty && AssignmentId != Guid.Empty && AssignmentRevision > 0 &&
        AllocationRevision > 0 && TeamId != Guid.Empty;

    internal bool Follows(ReportAssignment prior) =>
        (this with
        {
            Context = Context with { PlanRevision = prior.Context.PlanRevision },
            EmployeeRevision = prior.EmployeeRevision,
            AssignmentRevision = prior.AssignmentRevision,
            AllocationRevision = prior.AllocationRevision
        }) == prior &&
        Context.PlanRevision >= prior.Context.PlanRevision && EmployeeRevision >= prior.EmployeeRevision &&
        AssignmentRevision >= prior.AssignmentRevision && AllocationRevision >= prior.AllocationRevision;
}

internal readonly record struct ReportChecklistPin(ChecklistVersion Version, string Digest);
internal readonly record struct ReportReference(Guid Id, long Revision, string Digest);

internal sealed record ReportDraft(Guid Id, long ExpectedRevision, ReportAssignment Assignment,
    string Work, string Result, ImmutableArray<string> OpenPoints,
    ImmutableArray<SheetVersion> Media, ImmutableArray<ReportChecklistPin> Checklists);

// Per-attempt trusted inputs, never constructed from a report body. Resolve the
// exact ready document version and current visibility in precisely this assignment.
internal sealed record ReportMediaRelease(ReportAssignment For, SheetVersion Version, bool Ready, bool MayRead);
internal sealed record ReportChecklistRelease(ReportAssignment For, ChecklistCompletion Completion, ChecklistAccess Access);
internal sealed record ReportAccess(ReportAssignment For, bool Assigned, bool MayPrepare,
    ImmutableArray<ReportMediaRelease> Media, ImmutableArray<ReportChecklistRelease> Checklists,
    ImmutableArray<SheetVersion> RequiredMedia, ImmutableArray<ReportChecklistPin> RequiredChecklists);

internal enum ReportStatus { Conflict, Denied, Invalid, Incomplete, Prepared }
internal sealed record ReportPreparation(ReportStatus Status, WorkReport? Report = null);

// Evidence to consider for a separate, later authorized confirmation.
// A prepared report is neither signed, accepted, nor legal proof.
internal sealed class WorkReportVersion
{
    internal ReportReference Reference { get; }
    internal string? PreviousDigest { get; }
    internal ReportAssignment Assignment { get; }
    internal string Work { get; }
    internal string Result { get; }
    internal ImmutableArray<string> OpenPoints { get; }
    internal ImmutableArray<SheetVersion> Media { get; }
    internal ImmutableArray<ReportChecklistPin> Checklists { get; }

    internal WorkReportVersion(ReportDraft draft, string? previous)
    {
        PreviousDigest = previous;
        Assignment = draft.Assignment;
        Work = draft.Work;
        Result = draft.Result;
        OpenPoints = draft.OpenPoints;
        Media = [.. draft.Media.OrderBy(m => m.DocumentId).ThenBy(m => m.VersionId)];
        Checklists = [.. draft.Checklists.OrderBy(m => m.Version.ListId)];
        var revision = checked(draft.ExpectedRevision + 1);
        var digest = ReportDigest.Hash(writer =>
        {
            writer.Write("CraftOS work report v1");
            ReportDigest.Id(writer, draft.Id);
            writer.Write(revision);
            writer.Write(previous is not null);
            if (previous is not null) writer.Write(previous);
            ReportDigest.Assignment(writer, Assignment);
            writer.Write(Work);
            writer.Write(Result);
            writer.Write(OpenPoints.Length);
            foreach (var point in OpenPoints) writer.Write(point);
            writer.Write(Media.Length);
            foreach (var pin in Media) ReportDigest.Sheet(writer, pin);
            writer.Write(Checklists.Length);
            foreach (var pin in Checklists)
            {
                ReportDigest.Checklist(writer, pin.Version);
                writer.Write(pin.Digest);
            }
        });
        Reference = new(draft.Id, revision, digest);
    }

    internal ReportDraft Draft => new(Reference.Id, Reference.Revision - 1, Assignment,
        Work, Result, OpenPoints, Media, Checklists);
}

internal sealed class WorkReport
{
    private const int MaxEvidence = 16;
    private const int MaxOpen = 32;
    internal Guid Id { get; }
    internal ImmutableArray<WorkReportVersion> History { get; }
    internal WorkReportVersion? Latest => History.IsEmpty ? null : History[^1];

    internal WorkReport(Guid id)
    {
        if (id == Guid.Empty) throw new ArgumentException("Ungültige Berichtsreferenz.", nameof(id));
        Id = id;
        History = [];
    }

    private WorkReport(WorkReport previous, WorkReportVersion version)
    {
        Id = previous.Id;
        History = previous.History.Add(version);
    }

    internal ReportPreparation Prepare(ReportDraft draft, ReportAccess? current)
    {
        if (draft.Id != Id || draft.ExpectedRevision != (Latest?.Reference.Revision ?? 0) ||
            draft.ExpectedRevision == long.MaxValue ||
            (Latest is { } prior && !draft.Assignment.Follows(prior.Assignment)))
            return new(ReportStatus.Conflict);
        var status = Check(draft, current);
        if (status != ReportStatus.Prepared) return new(status);
        return new(status, new WorkReport(this, new(draft, Latest?.Reference.Digest)));
    }

    // Only the exact latest immutable report may be considered later. A hash
    // comparison is not signature verification or authorization to accept it.
    internal ReportStatus CheckCurrent(ReportReference reference, ReportAccess? current) =>
        Latest is { } latest && reference == latest.Reference
            ? Check(latest.Draft, current) : ReportStatus.Conflict;

    private static ReportStatus Check(ReportDraft draft, ReportAccess? current)
    {
        if (!draft.Assignment.Valid) return ReportStatus.Invalid;
        if (current is not { Assigned: true, MayPrepare: true } || current.For != draft.Assignment)
            return ReportStatus.Denied;
        if (string.IsNullOrWhiteSpace(draft.Work) || string.IsNullOrWhiteSpace(draft.Result) ||
            draft.OpenPoints.IsDefault || draft.Media.IsDefault || draft.Checklists.IsDefault)
            return ReportStatus.Incomplete;
        if (!ReportDigest.Text(draft.Work, 4096) || !ReportDigest.Text(draft.Result, 4096) ||
            draft.OpenPoints.Length > MaxOpen || draft.OpenPoints.Any(p => !ReportDigest.Text(p, 512)) ||
            !MediaSet(draft.Media) || !ChecklistSet(draft.Checklists, draft.Assignment.Context))
            return ReportStatus.Invalid;
        if (!MediaSet(current.RequiredMedia) || !ChecklistSet(current.RequiredChecklists, draft.Assignment.Context) ||
            current.Media.IsDefault || current.Checklists.IsDefault ||
            current.Media.Length > MaxEvidence || current.Checklists.Length > MaxEvidence)
            return ReportStatus.Denied;

        // Verify exact pins only. A different version, a partial bundle, or
        // a duplicate purported release cannot satisfy a report reference.
        var media = new HashSet<SheetVersion>();
        foreach (var release in current.Media)
        {
            if (release is not { Ready: true, MayRead: true } || release.For != draft.Assignment ||
                !ValidSheet(release.Version) || !media.Add(release.Version)) return ReportStatus.Denied;
        }
        if (!MediaSet([.. media])) return ReportStatus.Denied;

        var checklists = new HashSet<ReportChecklistPin>();
        foreach (var release in current.Checklists)
        {
            if (release is null || release.For != draft.Assignment ||
                !ReportDigest.TryChecklist(release.Completion, release.Access, out var pin) ||
                !checklists.Add(pin)) return ReportStatus.Denied;
        }
        if (!ChecklistSet([.. checklists], draft.Assignment.Context)) return ReportStatus.Denied;
        if (draft.Media.Any(pin => !media.Contains(pin)) ||
            draft.Checklists.Any(pin => !checklists.Contains(pin)) ||
            current.RequiredMedia.Any(pin => !media.Contains(pin)) ||
            current.RequiredChecklists.Any(pin => !checklists.Contains(pin)))
            return ReportStatus.Denied;
        if (current.RequiredMedia.Any(pin => !draft.Media.Contains(pin)) ||
            current.RequiredChecklists.Any(pin => !draft.Checklists.Contains(pin)))
            return ReportStatus.Incomplete;
        return ReportStatus.Prepared;
    }

    private static bool ValidSheet(SheetVersion pin) => pin.DocumentId != Guid.Empty && pin.VersionId != Guid.Empty &&
        pin.Version > 0 && ReportDigest.Valid(pin.Digest);

    private static bool MediaSet(ImmutableArray<SheetVersion> values) =>
        !values.IsDefault && values.Length <= MaxEvidence && values.All(ValidSheet) &&
        values.DistinctBy(v => v.DocumentId).Count() == values.Length &&
        values.DistinctBy(v => v.VersionId).Count() == values.Length;

    private static bool ChecklistSet(ImmutableArray<ReportChecklistPin> values, WorkContext context) =>
        !values.IsDefault && values.Length <= MaxEvidence && values.All(v =>
            v.Version.Context == context && v.Version.ListId != Guid.Empty && v.Version.Revision > 0 &&
            v.Version.TemplateId != Guid.Empty && v.Version.TemplateRevision > 0 && Enum.IsDefined(v.Version.Kind) &&
            ReportDigest.Valid(v.Digest)) &&
        values.DistinctBy(v => v.Version.ListId).Count() == values.Length;
}

// Internal versioned byte encoding: BinaryWriter's little-endian numeric
// primitives, length-prefixed strict UTF-8 strings, canonical UUID strings;
// explicit collection lengths, nullable markers and domain separators.
// The digest is evidence integrity, never a signature or access grant.
internal static class ReportDigest
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static bool Valid(string? digest) =>
        digest is { Length: 64 } && digest.All(char.IsAsciiHexDigitLower);

    internal static bool Text(string? value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit ||
            value.Any(c => char.IsControl(c) && c is not ('\n' or '\t'))) return false;
        try { return Utf8.GetByteCount(value) <= limit; }
        catch (EncoderFallbackException) { return false; }
    }

    internal static string Hash(Action<BinaryWriter> encode)
    {
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, Utf8, leaveOpen: true)) encode(writer);
        return Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()));
    }

    internal static void Id(BinaryWriter writer, Guid id) => writer.Write(id.ToString("D"));

    private static void Context(BinaryWriter writer, WorkContext c)
    {
        foreach (var id in new[] { c.TenantId, c.CompanyId, c.BranchId, c.UserId, c.MembershipId,
                     c.CustomerId, c.ProjectId, c.TaskId, c.PackageId, c.OrderId, c.SiteId }) Id(writer, id);
        writer.Write(c.PlanRevision);
    }

    internal static void Assignment(BinaryWriter writer, ReportAssignment a)
    {
        Context(writer, a.Context);
        Id(writer, a.EmployeeId);
        writer.Write(a.EmployeeRevision);
        Id(writer, a.AppointmentId);
        Id(writer, a.AssignmentId);
        writer.Write(a.AssignmentRevision);
        writer.Write(a.AllocationRevision);
        writer.Write(a.TeamId.HasValue);
        if (a.TeamId is Guid team) Id(writer, team);
    }

    internal static void Sheet(BinaryWriter writer, SheetVersion s)
    {
        Id(writer, s.DocumentId);
        Id(writer, s.VersionId);
        writer.Write(s.Version);
        writer.Write(s.Digest);
    }

    internal static void Checklist(BinaryWriter writer, ChecklistVersion c)
    {
        Context(writer, c.Context);
        Id(writer, c.ListId);
        writer.Write(c.Revision);
        Id(writer, c.TemplateId);
        writer.Write(c.TemplateRevision);
        writer.Write((int)c.Kind);
    }

    // Trusted completion is rechecked with the exact current checklist authority.
    // Hash definition, answers and sheet pins, not just its ID/revision.
    internal static bool TryChecklist(ChecklistCompletion? completion, ChecklistAccess? access, out ReportChecklistPin pin)
    {
        pin = default;
        if (completion is null || completion.Definition is not { } definition ||
            definition.Fields.Length > 256 || definition.Sheets.Length > 32 ||
            definition.Fields.Any(f => !Text(f.Title, 512)) ||
            completion.Answers.IsDefault || completion.Answers.Length > 256 ||
            completion.Answers.Any(a => a.Text is not null && !Text(a.Text, 4096)))
            return false;
        var checkedResult = definition.Complete(new(definition.Version, completion.Answers), access);
        if (checkedResult.Status != ChecklistStatus.Completed) return false;
        var digest = Hash(writer =>
        {
            writer.Write("CraftOS report checklist evidence v1");
            Checklist(writer, definition.Version);
            writer.Write(definition.Fields.Length);
            foreach (var field in definition.Fields)
            {
                Id(writer, field.Id);
                writer.Write(field.Title);
                writer.Write((int)field.Kind);
                writer.Write(field.Required);
            }
            writer.Write(definition.Sheets.Length);
            foreach (var sheet in definition.Sheets.OrderBy(s => s.DocumentId)) Sheet(writer, sheet);
            writer.Write(completion.Answers.Length);
            foreach (var answer in completion.Answers.OrderBy(a => a.FieldId))
            {
                Id(writer, answer.FieldId);
                writer.Write(answer.Flag.HasValue);
                if (answer.Flag.HasValue) writer.Write(answer.Flag.Value);
                writer.Write(answer.Number.HasValue);
                if (answer.Number.HasValue)
                    foreach (var part in decimal.GetBits(answer.Number.Value)) writer.Write(part);
                writer.Write(answer.Text is not null);
                if (answer.Text is not null) writer.Write(answer.Text);
            }
        });
        pin = new(definition.Version, digest);
        return true;
    }
}
