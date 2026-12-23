using System.Collections.Immutable;
using System.Security.Cryptography;

namespace CraftOS.FieldService;

internal enum ChecklistKind { Installation = 1, Inspection, Maintenance }
internal enum FieldKind { Step = 1, YesNo, Number, Text }
internal enum ChecklistStatus { Conflict, Denied, Invalid, Incomplete, Provisional, Completed }

internal readonly record struct WorkContext(Guid TenantId, Guid CompanyId, Guid BranchId, Guid UserId,
    Guid MembershipId, Guid CustomerId, Guid ProjectId, long PlanRevision, Guid TaskId, Guid PackageId,
    Guid OrderId, Guid SiteId)
{
    internal bool Valid => TenantId != Guid.Empty && CompanyId != Guid.Empty && BranchId != Guid.Empty &&
        UserId != Guid.Empty && MembershipId != Guid.Empty && CustomerId != Guid.Empty && ProjectId != Guid.Empty &&
        PlanRevision > 0 && TaskId != Guid.Empty && PackageId != Guid.Empty && OrderId != Guid.Empty && SiteId != Guid.Empty;
}

internal readonly record struct ChecklistVersion(WorkContext Context, Guid ListId, long Revision,
    Guid TemplateId, long TemplateRevision, ChecklistKind Kind);
internal readonly record struct ChecklistField(Guid Id, string Title, FieldKind Kind, bool Required);
internal readonly record struct SheetVersion(Guid DocumentId, Guid VersionId, long Version, string Digest);

internal readonly record struct FieldAnswer(Guid FieldId, bool? Flag = null, decimal? Number = null, string? Text = null)
{
    internal bool Matches(FieldKind kind) => kind switch
    {
        FieldKind.Step or FieldKind.YesNo => Flag.HasValue && Number is null && Text is null,
        FieldKind.Number => Number.HasValue && Flag is null && Text is null,
        FieldKind.Text => !string.IsNullOrWhiteSpace(Text) && !Text.Contains('\0') && Flag is null && Number is null,
        _ => false
    };
}

internal sealed record ChecklistDraft(ChecklistVersion Version, ImmutableArray<FieldAnswer> Answers);

// Trusted, per-attempt inputs only. Neither a draft nor a past completion grants access.
internal sealed record SheetRelease(ChecklistVersion For, SheetVersion Sheet, bool Released, bool MayRead,
    ImmutableArray<byte> Content);
internal sealed record ChecklistAccess(ChecklistVersion For, bool Assigned, bool MayComplete,
    ImmutableArray<SheetRelease> Sheets);

internal sealed record ChecklistCompletion(SiteChecklist Definition, ImmutableArray<FieldAnswer> Answers);
internal sealed record ChecklistResult(ChecklistStatus Status, ChecklistCompletion? Completion = null);

// One authoritative list revision. Immutable history keeps the exact references, never the file bytes or grants.
internal sealed class SiteChecklist
{
    public ChecklistVersion Version { get; }
    public ImmutableArray<ChecklistField> Fields { get; }
    public ImmutableArray<SheetVersion> Sheets { get; }

    public SiteChecklist(ChecklistVersion version, ImmutableArray<ChecklistField> fields, ImmutableArray<SheetVersion> sheets)
    {
        if (!version.Context.Valid || version.ListId == Guid.Empty || version.Revision <= 0 ||
            version.TemplateId == Guid.Empty || version.TemplateRevision <= 0 || !Enum.IsDefined(version.Kind))
            throw new ArgumentException("Ungültiger Listenstand.", nameof(version));
        if (fields.IsDefaultOrEmpty || fields.Any(f => f.Id == Guid.Empty || string.IsNullOrWhiteSpace(f.Title) ||
                !Enum.IsDefined(f.Kind)) || fields.DistinctBy(f => f.Id).Count() != fields.Length)
            throw new ArgumentException("Ungültige oder leere Vorlage.", nameof(fields));
        if (sheets.IsDefaultOrEmpty || sheets.Any(s => s.DocumentId == Guid.Empty || s.VersionId == Guid.Empty ||
                s.Version <= 0 || s.Digest is not { Length: 64 } || !s.Digest.All(char.IsAsciiHexDigitLower)) ||
            sheets.DistinctBy(s => s.DocumentId).Count() != sheets.Length ||
            sheets.DistinctBy(s => s.VersionId).Count() != sheets.Length)
            throw new ArgumentException("Ungültige oder mehrdeutige Dokumentzuordnung.", nameof(sheets));

        Version = version;
        Fields = fields;
        Sheets = sheets;
    }

    public ChecklistStatus Preview(ChecklistDraft draft)
    {
        if (draft.Version != Version) return ChecklistStatus.Conflict;
        if (draft.Answers.IsDefaultOrEmpty) return ChecklistStatus.Incomplete;
        var definitions = Fields.ToDictionary(f => f.Id);
        var seen = new HashSet<Guid>();
        var open = false;
        foreach (var answer in draft.Answers)
        {
            if (!definitions.TryGetValue(answer.FieldId, out var field) || !seen.Add(answer.FieldId) ||
                !answer.Matches(field.Kind)) return ChecklistStatus.Invalid;
            if (field.Kind == FieldKind.Step && answer.Flag != true) open = true;
        }
        return open || Fields.Any(f => f.Required && !seen.Contains(f.Id))
            ? ChecklistStatus.Incomplete : ChecklistStatus.Provisional;
    }

    public ImmutableArray<byte>? ReadSheet(SheetVersion requested, ChecklistAccess? current)
    {
        if (current is null || !Sheets.Contains(requested) || !Released(current)) return null;
        return current.Sheets.Single(s => s.Sheet == requested).Content;
    }

    public ChecklistResult Complete(ChecklistDraft draft, ChecklistAccess? current)
    {
        if (current is not { MayComplete: true } || !Released(current)) return new(ChecklistStatus.Denied);
        var status = Preview(draft);
        return status == ChecklistStatus.Provisional
            ? new(ChecklistStatus.Completed, new(this, draft.Answers))
            : new(status);
    }

    private bool Released(ChecklistAccess? current)
    {
        // One exact bundle, independent of input order. Never combine partial releases or select "latest".
        if (current is not { Assigned: true } || current.For != Version || current.Sheets.IsDefault ||
            current.Sheets.Length != Sheets.Length) return false;
        var required = Sheets.ToHashSet();
        foreach (var item in current.Sheets)
        {
            if (item is not { Released: true, MayRead: true } || item.For != Version ||
                !required.Remove(item.Sheet) || item.Content.IsDefaultOrEmpty ||
                Convert.ToHexStringLower(SHA256.HashData(item.Content.AsSpan())) != item.Sheet.Digest) return false;
        }
        return required.Count == 0;
    }
}
