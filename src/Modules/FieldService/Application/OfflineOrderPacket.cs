using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace CraftOS.FieldService;

// Internal neutral facts for the already validated own assignment, mapped by
// the future server adapter. Not a route contract, device proof or access right.
// The origin must be the configured trusted HTTPS origin, not request headers.
internal sealed record OfflinePacketScope(string Origin, Guid TenantId, Guid CompanyId, Guid UserId,
    Guid MembershipId, Guid DeviceId, Guid BranchId, Guid EmployeeId, long EmployeeRevision,
    Guid AppointmentId, long AllocationRevision, Guid? TeamId, Guid AssignmentId, long AssignmentRevision,
    Guid CustomerId, Guid ProjectId, long ProjectRevision, Guid TaskId, Guid PackageId, Guid OrderId, Guid SiteId)
{
    internal WorkContext Context => new(TenantId, CompanyId, BranchId, UserId, MembershipId, CustomerId,
        ProjectId, ProjectRevision, TaskId, PackageId, OrderId, SiteId);
}

// The future adapter must derive these facts under the existing exact
// assignment and device-grant locks. True flags are not transport credentials.
internal sealed record OfflinePacketObservation(OfflinePacketScope Scope, string OrderNumber,
    DateTime BookingStartUtc, DateTime BookingEndUtc, DateTime ObservedAtUtc);
internal sealed record OfflinePacketReadEvidence(OfflinePacketScope Scope, long GrantRevision,
    bool CurrentAssignment, bool CurrentPersonalDeviceGrant, DateTime GrantExpiresUtc, DateTime PacketDeadlineUtc);

internal readonly record struct OfflinePacketContent(int Size, string Digest);
internal sealed record OfflinePacketDocument(SheetVersion Sheet, OfflinePacketContent Content,
    ImmutableArray<byte> Bytes);
internal sealed record OfflinePacketComposition(OfflinePacketScope Scope, Guid Generation, long DownloadGrantRevision,
    ChecklistVersion Checklist, ImmutableArray<byte> OrderBytes, ImmutableArray<byte> ChecklistBytes,
    ImmutableArray<OfflinePacketDocument> Documents, ImmutableArray<byte> CanonicalManifest,
    string ManifestDigest, DateTime ExpiresUtc);

// Pure composition of one immutable synthetic/testable packet, no persistence,
// download/receipt, new authorization or public return value. The caller must
// establish the entire authority and hold it through composition and delivery.
internal static class OfflineOrderPacket
{
    internal const long MaxExactRevision = 9_007_199_254_740_991;
    internal const int MaxMetadata = 256 * 1024;
    internal const int MaxDocument = 4 * 1024 * 1024;
    internal const int MaxPackage = 16 * 1024 * 1024;
    internal const int MaxDocuments = 32;
    private const int MaxMobileV1Fields = 100;
    private const int MaxMobileV1TitleCodeUnits = 200;
    private static readonly JsonSerializerOptions Encoding = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static bool Revision(long value) => value is > 0 and <= MaxExactRevision;
    private static string Id(Guid id) => id.ToString("D");
    private static bool Origin(string? value) =>
        value is { Length: > 0 and <= 512 } && value.All(c => c is >= '!' and <= '~')
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == "https" && !string.IsNullOrEmpty(uri.Host)
        && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment)
        && uri.AbsolutePath == "/" && uri.GetLeftPart(UriPartial.Authority) == value;
    private static bool ValidScope(OfflinePacketScope s) =>
        Origin(s.Origin) && s.Context.Valid && s.DeviceId != Guid.Empty && s.EmployeeId != Guid.Empty
        && s.AppointmentId != Guid.Empty && s.AssignmentId != Guid.Empty && s.TeamId != Guid.Empty
        && Revision(s.EmployeeRevision) && Revision(s.AllocationRevision)
        && Revision(s.AssignmentRevision) && Revision(s.ProjectRevision);
    private static bool Text(string? value, int limit) =>
        value is { Length: > 0 } && value.Length <= limit && !string.IsNullOrWhiteSpace(value)
        && !value.Any(char.IsControl);

    // Match decodeOfflineOrderMetadata and ChecklistDefinition before JSON
    // serialization can replace unpaired surrogates. Dart trim includes BOM.
    private static bool MobileV1Title(string title)
    {
        if (title.Length > MaxMobileV1TitleCodeUnits) return false;
        var hasText = false;
        for (var i = 0; i < title.Length;)
        {
            if (!Rune.TryGetRuneAt(title, i, out var rune) || Rune.IsControl(rune)) return false;
            if (rune.Value != 0xFEFF && !Rune.IsWhiteSpace(rune)) hasText = true;
            i += rune.Utf16SequenceLength;
        }
        return hasText;
    }

    private static bool Utc(DateTime value) => value.Kind == DateTimeKind.Utc;
    private static byte[] Json(object?[] value) => JsonSerializer.SerializeToUtf8Bytes(value, Encoding);
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static OfflinePacketContent Reference(ImmutableArray<byte> bytes) => new(bytes.Length, Hash(bytes.AsSpan()));

    internal static OfflinePacketComposition? Compose(OfflinePacketObservation? observed, Guid generation,
        SiteChecklist? checklist, ChecklistAccess? released, OfflinePacketReadEvidence? evidence, DateTime serverNowUtc)
    {
        if (observed is not { Scope: { } scope } || evidence is not { CurrentAssignment: true, CurrentPersonalDeviceGrant: true }
            || evidence.Scope != scope || !ValidScope(scope) || generation == Guid.Empty || !Revision(evidence.GrantRevision)
            || !Text(observed.OrderNumber, 120)
            || !Utc(observed.BookingStartUtc) || !Utc(observed.BookingEndUtc) || !Utc(observed.ObservedAtUtc)
            || !Utc(serverNowUtc) || !Utc(evidence.GrantExpiresUtc) || !Utc(evidence.PacketDeadlineUtc)
            || observed.BookingStartUtc >= observed.BookingEndUtc || observed.ObservedAtUtc > serverNowUtc
            || observed.BookingEndUtc <= serverNowUtc || evidence.GrantExpiresUtc <= serverNowUtc
            || evidence.PacketDeadlineUtc <= serverNowUtc
            || evidence.GrantExpiresUtc - serverNowUtc > TimeSpan.FromHours(720)
            || checklist is null || checklist.Version.Context != scope.Context
            || !Revision(checklist.Version.Revision) || !Revision(checklist.Version.TemplateRevision)
            || checklist.Sheets.Length > MaxDocuments || checklist.Fields.Length > MaxMobileV1Fields
            || checklist.Fields.Any(f => !MobileV1Title(f.Title))
            || checklist.Sheets.Any(s => !Revision(s.Version))
            || released is not { Assigned: true } || released.For != checklist.Version
            || released.Sheets.IsDefault || released.Sheets.Length != checklist.Sheets.Length)
            return null;

        var expiry = new[] { observed.BookingEndUtc, evidence.GrantExpiresUtc, evidence.PacketDeadlineUtc }.Min();
        // Validate counts and bounds before reading/hashing document contents.
        // The real streaming adapter must enforce these limits before buffers
        // are allocated, and repeat its own authority/time checks afterwards.
        var required = checklist.Sheets.ToHashSet();
        long bytes = 0;
        foreach (var sheet in released.Sheets)
        {
            if (sheet is not { Released: true, MayRead: true } || sheet.For != checklist.Version
                || !required.Remove(sheet.Sheet) || sheet.Content.IsDefaultOrEmpty || sheet.Content.Length > MaxDocument)
                return null;
            bytes += sheet.Content.Length;
            if (bytes > MaxPackage) return null;
        }
        if (required.Count != 0) return null;

        var documents = released.Sheets.OrderBy(s => Id(s.Sheet.DocumentId), StringComparer.Ordinal)
            .Select(s => new OfflinePacketDocument(s.Sheet, new(s.Content.Length, s.Sheet.Digest), s.Content))
            .ToImmutableArray();
        // Minimal existing order selection + exact immutable checklist.
        // No customer addresses, private notes, general DMS metadata or rights.
        var orderBytes = ImmutableArray.CreateRange(Json([
            "CraftOS offline order metadata v1", observed.OrderNumber, Id(scope.AssignmentId), scope.AssignmentRevision,
            scope.AllocationRevision, scope.ProjectRevision, Id(scope.TaskId), Id(scope.PackageId), Id(scope.OrderId), Id(scope.SiteId)
        ]));
        var v = checklist.Version;
        var checklistBytes = ImmutableArray.CreateRange(Json([
            "CraftOS offline checklist metadata v1", Id(v.ListId), v.Revision, Id(v.TemplateId), v.TemplateRevision, (int)v.Kind,
            checklist.Fields.Select(f => new object?[] { Id(f.Id), f.Title, (int)f.Kind, f.Required }).ToArray(),
            documents.Select(d => new object?[] { Id(d.Sheet.DocumentId), Id(d.Sheet.VersionId), d.Sheet.Version, d.Sheet.Digest }).ToArray()
        ]));
        if (orderBytes.Length > MaxMetadata || checklistBytes.Length > MaxMetadata
            || bytes + orderBytes.Length + checklistBytes.Length > MaxPackage) return null;

        // The existing checklist verifier proves every exact required sheet
        // once, including actual SHA-256, with no latest/version substitution.
        // It does not grant completion; MayComplete is deliberately unused.
        if (checklist.ReadSheet(checklist.Sheets[0], released) is null) return null;

        var order = Reference(orderBytes);
        var definition = Reference(checklistBytes);
        // MUST match Dart OfflineOrderManifest.digest v1 field order and
        // primitive types byte for byte. Expiry is separate read authority
        // evidence, never part of identity or a self-issued permit.
        var manifestFields = new List<object?>
        {
            "CraftOS offline order package v1",
            new object?[] { scope.Origin, Id(scope.TenantId), Id(scope.CompanyId), Id(scope.UserId),
                Id(scope.MembershipId), Id(scope.DeviceId), Id(scope.BranchId), Id(scope.EmployeeId), scope.EmployeeRevision,
                Id(scope.AppointmentId), scope.AllocationRevision, scope.TeamId is Guid team ? Id(team) : null,
                Id(scope.AssignmentId), scope.AssignmentRevision, Id(scope.CustomerId), Id(scope.ProjectId),
                scope.ProjectRevision, Id(scope.TaskId), Id(scope.PackageId), Id(scope.OrderId), Id(scope.SiteId) },
            new object?[] { Id(generation), evidence.GrantRevision },
            new object?[] { Id(v.ListId), v.Revision, Id(v.TemplateId), v.TemplateRevision },
            new object?[] { order.Size, order.Digest }, new object?[] { definition.Size, definition.Digest }
        };
        foreach (var d in documents)
            manifestFields.Add(new object?[] { Id(d.Sheet.DocumentId), Id(d.Sheet.VersionId), d.Sheet.Version, d.Content.Size, d.Content.Digest });
        var manifest = ImmutableArray.CreateRange(Json(manifestFields.ToArray()));
        return new(scope, generation, evidence.GrantRevision, v, orderBytes, checklistBytes, documents,
            manifest, Hash(manifest.AsSpan()), expiry);
    }
}
