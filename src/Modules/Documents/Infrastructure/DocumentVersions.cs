using System.Text;
using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Documents;

public sealed partial class DocumentService
{
    public async Task<DocumentEntry> Submit(Guid tenantId, Guid id, SubmitVersion input, CancellationToken ct)
    {
        if (input.ParentId == Guid.Empty || input.Revision < 1 || string.IsNullOrWhiteSpace(input.Reason) ||
            input.Reason.Length > 200 || input.Reason.Any(char.IsControl) ||
            input.Content is not { Length: >= 8 and <= 4194304 } || !UploadRules.Matches(input.Format, input.Content))
            throw Invalid();
        var name = UploadRules.FileName(input.FileName, input.Format);
        var digest = UploadRules.Hash(input.Content);
        var entry = await Read(tenantId, id, ct);
        if (!entry.CanEdit) throw Forbidden();
        if (await targets.Describe(tenantId, entry.Links, true, ct) == null) throw Missing();
        var versionId = Guid.CreateVersion7();
        await Scope(tenantId, "dms.add", async actor =>
        {
            var item = await Get(actor, id, ct);
            var record = item.Record;
            var current = item.Version;
            if (!View(actor, item).CanEdit) throw Forbidden();
            if (record.Incoming || record.Revision != input.Revision || current.Id != input.ParentId) throw Conflict();
            if (current.Format != input.Format || current.Digest == digest) throw Invalid();
            if (current.Format == "odt" && name != $"CraftOS-{current.Id}.odt") throw Conflict();
            var last = await Versions(tenantId).Where(v => v.DocumentId == id).MaxAsync(v => v.Version, ct);
            // Reserve a single successor. While scanning, the old approved version stays readable.
            db.Entry(record).CurrentValues.SetValues(record with { Incoming = true });
            db.Add(new StoredVersion(tenantId, versionId, id, checked(last + 1),
                current.Format == "odt" ? current.FileName : name, current.Format, input.Content.Length,
                digest, "pending", null, actor.UserId, time.GetUtcNow().UtcDateTime, current.Id, input.Reason.Trim()));
            db.Add(new Quarantine(tenantId, versionId, input.Content));
            return await db.SaveChangesAsync(ct);
        }, ct);
        return await Retry(tenantId, id, ct, versionId);
    }

    private IQueryable<StoredVersion> Released(ModuleActor actor, Guid id) =>
        Versions(actor.TenantId).Where(v => v.DocumentId == id && v.State == "ready" &&
            Records(actor).Any(d => d.Id == id) && db.Set<FileIndex>().Any(index =>
                index.TenantId == actor.TenantId && index.VersionId == v.Id));

    public async Task<VersionPage> History(Guid tenantId, Guid id, long? before, CancellationToken ct)
    {
        if (before is <= 0) throw Invalid();
        var current = await Read(tenantId, id, ct);
        if (current.File.State != "ready") throw Missing();
        return await Scope(tenantId, "dms.read", async actor =>
        {
            var query = Released(actor, id).AsNoTracking();
            if (before is long cursor) query = query.Where(v => v.Version < cursor);
            var rows = await query.OrderByDescending(v => v.Version).Take(26)
                .Select(v => new { Version = v, Recognized = db.Set<RecognizedText>().Any(t =>
                    t.TenantId == tenantId && t.VersionId == v.Id && t.Digest == v.Digest) }).ToArrayAsync(ct);
            return new VersionPage(rows.Take(25).Select(r =>
                new VersionInfo(FileView(r.Version), r.Version.CreatedAt, r.Recognized)).ToArray(),
                rows.Length > 25 ? rows[24].Version.Version : null);
        }, ct);
    }

    private Task<FileEntry> ReleasedFile(Guid tenantId, Guid id, Guid versionId, CancellationToken ct) =>
        Scope(tenantId, "dms.read", async actor => FileView(await Released(actor, id).AsNoTracking()
            .SingleOrDefaultAsync(v => v.Id == versionId, ct) ?? throw Missing()), ct);

    private Task<Recognition?> Existing(Guid tenantId, Guid id, Guid versionId, CancellationToken ct) =>
        Scope(tenantId, "dms.read", actor =>
            (from version in Released(actor, id)
             join text in db.Set<RecognizedText>() on new { version.TenantId, VersionId = version.Id, version.Digest }
                equals new { text.TenantId, text.VersionId, text.Digest }
             where version.Id == versionId
             select new Recognition(version.Id, text.Digest, text.Content, text.Confidence, text.Pages,
                 text.Engine, text.CreatedAt)).SingleOrDefaultAsync(ct), ct);

    internal static void ValidateRecognition(ProcessedDocument result)
    {
        if (result.State == "rejected") throw Invalid();
        if (result.State != "recognized" || string.IsNullOrWhiteSpace(result.Text) ||
            Encoding.UTF8.GetByteCount(result.Text) > 131072 ||
            result.Text.Any(c => char.IsControl(c) && c is not ('\n' or '\t')) ||
            result.Confidence is < 0 or > 100 || result.Pages is < 1 or > 10 ||
            string.IsNullOrWhiteSpace(result.Engine) || result.Engine.Length > 48 ||
            !result.Engine.StartsWith("tesseract ", StringComparison.Ordinal) || result.Engine.Any(char.IsControl))
            throw Unavailable();
    }

    public async Task<Recognition> Text(Guid tenantId, Guid id, Guid versionId, bool recognize, CancellationToken ct)
    {
        var entry = await Read(tenantId, id, ct);
        if (recognize && !entry.CanEdit) throw Forbidden();
        var existing = await Existing(tenantId, id, versionId, ct);
        if (existing != null) return existing;
        if (!recognize) throw Missing();
        var file = await ReleasedFile(tenantId, id, versionId, ct);
        if (file.Format is not ("pdf" or "png")) throw Invalid();
        var content = await Download(tenantId, id, ct, versionId);
        var result = await processor.Process(file.Format, content.Content, ct);
        ValidateRecognition(result);
        var current = await Read(tenantId, id, ct);
        if (!current.CanEdit) throw Forbidden();
        await Scope(tenantId, "dms.add", async actor =>
        {
            var item = await Get(actor, id, ct);
            if (!View(actor, item).CanEdit) throw Forbidden();
            var version = await Released(actor, id).SingleOrDefaultAsync(v => v.Id == versionId, ct) ?? throw Missing();
            if (version.Digest != file.Digest) throw Conflict();
            db.Add(new RecognizedText(tenantId, versionId, version.Digest, result.Text!, result.Confidence,
                result.Pages, result.Engine!, time.GetUtcNow().UtcDateTime, actor.UserId));
            return await db.SaveChangesAsync(ct);
        }, ct);
        return await Existing(tenantId, id, versionId, ct) ?? throw Missing();
    }
}
