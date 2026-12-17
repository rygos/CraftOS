using System.Security.Cryptography;
using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Documents;

internal static class UploadRules
{
    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    internal static bool Matches(string? format, ReadOnlySpan<byte> content) => format switch
    {
        "odt" => content.StartsWith("PK\u0003\u0004"u8),
        "png" => content.Length >= 45 &&
            content.StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10]) &&
            content.Slice(8, 8).SequenceEqual("\0\0\0\rIHDR"u8) &&
            content[^12..^4].SequenceEqual("\0\0\0\0IEND"u8),
        "pdf" => content.StartsWith("%PDF-"u8) && content.TrimEnd("\r\n\t "u8).EndsWith("%%EOF"u8),
        "txt" => !content.Contains((byte)0) && System.Text.Unicode.Utf8.IsValid(content),
        _ => false
    };

    internal static string FileName(string? name, string? format) =>
        string.IsNullOrWhiteSpace(name) || name.Length > 140 || !char.IsAsciiLetterOrDigit(name[0]) ||
        name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or ' ' or '-' or '_')) ||
        !name.EndsWith("." + format, StringComparison.OrdinalIgnoreCase) ? throw Invalid() : name;
}

public sealed partial class DocumentService
{
    public async Task<DocumentEntry> Upload(Guid tenantId, UploadDocument input, CancellationToken ct)
    {
        var links = input.Links ?? throw Invalid();
        if (links.CustomerId == Guid.Empty || links.EquipmentId.HasValue && !links.PropertyId.HasValue ||
            string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 160 || input.Title.Any(char.IsControl) ||
            input.Content is not { Length: >= 8 and <= 4194304 } || !UploadRules.Matches(input.Format, input.Content))
            throw Invalid();
        var name = UploadRules.FileName(input.FileName, input.Format);
        await Scope(tenantId, "dms.add", _ => Task.FromResult(true), ct);
        if (await targets.Describe(tenantId, links, true, ct) == null) throw Missing();
        var documentId = Guid.CreateVersion7();
        var versionId = Guid.CreateVersion7();
        var now = time.GetUtcNow().UtcDateTime;
        var digest = UploadRules.Hash(input.Content);
        await Scope(tenantId, "dms.add", async actor =>
        {
            if (input.Team && !actor.Can("documents.team.read")) throw Forbidden();
            db.Add(new DocumentRecord(tenantId, documentId, links.CustomerId, links.PropertyId, links.ProjectId,
                links.EquipmentId, actor.UserId, actor.MembershipId, input.Team, input.Title.Trim(), now, 1,
                null, null, null, null, null));
            db.Add(new StoredVersion(tenantId, versionId, documentId, 1, name, input.Format!, input.Content.Length,
                digest, "pending", null, actor.UserId, now));
            db.Add(new Quarantine(tenantId, versionId, input.Content));
            return await db.SaveChangesAsync(ct);
        }, ct);
        return await Retry(tenantId, documentId, ct, versionId);
    }

    private async Task<ScanOutcome> Inspect(StorageAddress key, byte[] bytes, StoredVersion version, CancellationToken ct)
    {
        if (UploadRules.Hash(bytes) != version.Digest) return ScanOutcome.Rejected;
        var outcome = await scanner.Check(bytes, ct);
        if (outcome != ScanOutcome.Clean) return outcome;
        try
        {
            if (version.Format == "odt")
            {
                var result = await processor.Process("odt", bytes, ct);
                if (result.State != "valid")
                    return result.State == "rejected" ? ScanOutcome.Rejected : ScanOutcome.Unavailable;
            }
            await objects.Put(key, bytes, ct);
            var stored = await objects.Get(key, bytes.Length, ct);
            return UploadRules.Hash(stored) == version.Digest ? ScanOutcome.Clean : ScanOutcome.Unavailable;
        }
        catch (ModuleException e) when (e.Failure == Failure.Unavailable) { return ScanOutcome.Unavailable; }
    }

    public async Task<DocumentEntry> Retry(Guid tenantId, Guid id, CancellationToken ct, Guid? versionId = null)
    {
        var entry = await Read(tenantId, id, ct, true);
        if (!entry.CanRetry || (versionId != null || entry.File.ParentId != null) && entry.File.Id != versionId)
            throw Conflict();
        var pending = await Scope(tenantId, "dms.scan", async actor =>
        {
            var item = await Get(actor, id, ct, true);
            if (!View(actor, item).CanRetry || item.Version.Id != entry.File.Id) throw Conflict();
            var bytes = await db.Set<Quarantine>().Where(q => q.TenantId == tenantId && q.VersionId == item.Version.Id)
                .Select(q => q.Content).SingleOrDefaultAsync(ct) ?? throw Conflict();
            return (item.Version, bytes);
        }, ct);

        // No external I/O while either the membership or the document transaction is open.
        var key = new StorageAddress(tenantId, id, pending.Version.Id);
        var outcome = await Inspect(key, pending.bytes, pending.Version, ct);
        if (await targets.Describe(tenantId, entry.Links, true, ct) == null) throw Missing();
        await Scope(tenantId, "dms.scan", async actor =>
        {
            var item = await Get(actor, id, ct, true);
            var file = item.Version;
            if (!View(actor, item).CanRetry || file.Id != pending.Version.Id || file.State != pending.Version.State ||
                file.Digest != pending.Version.Digest) throw Conflict();
            var now = time.GetUtcNow().UtcDateTime;
            var state = outcome switch { ScanOutcome.Clean => "ready", ScanOutcome.Rejected => "rejected", _ => "unavailable" };
            db.Entry(file).CurrentValues.SetValues(file with { State = state, CheckedAt = state == "unavailable" ? null : now });
            if (state != "unavailable")
            {
                if (file.ParentId.HasValue)
                {
                    var row = item.Record;
                    if (!row.Incoming || (await Get(actor, id, ct)).Version.Id != file.ParentId) throw Conflict();
                    var revised = row with { Incoming = false };
                    if (state == "ready")
                    {
                        revised = revised with
                        {
                            Revision = checked(row.Revision + 1), Category = null, DocumentDate = null,
                            ResponsibleId = null, DueOn = null, CompletedAt = null
                        };
                    }
                    db.Entry(row).CurrentValues.SetValues(revised);
                }
                var changed = await db.Set<Quarantine>().Where(q => q.TenantId == tenantId && q.VersionId == file.Id && q.Content != null)
                    .ExecuteUpdateAsync(change => change.SetProperty(q => q.Content, (byte[]?)null), ct);
                if (changed != 1) throw Conflict();
            }
            await db.SaveChangesAsync(ct);
            if (state == "ready")
            {
                db.Add(new FileIndex(tenantId, file.Id, item.Record.Title.ToUpperInvariant(), now));
                if (file.Format == "txt")
                    db.AddRange(SearchSegment.Split(tenantId, file.Id, file.Digest, pending.bytes));
                await db.SaveChangesAsync(ct);
            }
            return true;
        }, ct);
        return await Read(tenantId, id, ct, true);
    }

    public async Task<DocumentContent> Download(Guid tenantId, Guid id, CancellationToken ct, Guid? versionId = null)
    {
        var entry = await Read(tenantId, id, ct);
        var file = versionId is Guid specific ? await ReleasedFile(tenantId, id, specific, ct) : entry.File;
        if (file.State != "ready" || file.Digest == null) throw Missing();
        var bytes = await objects.Get(new StorageAddress(tenantId, id, file.Id), file.Size, ct);
        if (UploadRules.Hash(bytes) != file.Digest || !UploadRules.Matches(file.Format, bytes)) throw Unavailable();
        var checkedAgain = await Read(tenantId, id, ct);
        if (checkedAgain.File.State != "ready" || versionId == null && checkedAgain.File.Id != file.Id) throw Conflict();
        if (versionId.HasValue && await ReleasedFile(tenantId, id, file.Id, ct) != file) throw Conflict();
        return new(file.FileName, file.Format switch
        {
            "odt" => "application/vnd.oasis.opendocument.text",
            "png" => "image/png", "pdf" => "application/pdf", "txt" => "text/plain; charset=utf-8", _ => throw Invalid()
        }, bytes);
    }
}
