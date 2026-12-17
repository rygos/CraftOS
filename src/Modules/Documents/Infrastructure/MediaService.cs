using System.Security.Cryptography;
using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Documents;

public sealed class MediaService(DocumentsDbContext db, ITenantGate gate, IUploadScanner scanner) : IVariantMedia
{
    private static bool CanRead(ModuleActor actor) =>
        actor.Can("catalog.products.read") && actor.Can("documents.catalog.read");
    private static bool CanEdit(ModuleActor actor) => CanRead(actor) && actor.Can("documents.catalog.edit");

    private IQueryable<ArticleFile> Active(Guid tenantId, Guid variantId) =>
        db.Set<ArticleFile>().Where(f => f.TenantId == tenantId && f.VariantId == variantId && f.WithdrawnAt == null);

    public Task<ArticleMediaPage> List(Guid tenantId, Guid variantId, Guid? after, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "documents.read", CanRead, async _ =>
        {
            var query = Active(tenantId, variantId);
            if (after is Guid cursor) query = query.Where(f => f.Id.CompareTo(cursor) > 0);
            var files = await query.OrderBy(f => f.Id).Take(26).Select(f => new ArticleMedia(f.Id, f.VariantId,
                f.Name, f.Format, f.Attribution, f.Digest, f.Content.Length, f.OccurredAt)).ToArrayAsync(ct);
            return new ArticleMediaPage(files.Take(25).ToArray(), files.Length > 25 ? files[24].Id : null);
        }, ct);

    private async Task RequireClean(byte[] bytes, CancellationToken ct)
    {
        var outcome = await scanner.Check(bytes, ct);
        if (outcome == ScanOutcome.Unavailable) throw Unavailable();
        if (outcome != ScanOutcome.Clean) throw Invalid();
    }

    public async Task<ArticleMedia> Add(Guid tenantId, Guid variantId, NewArticleFile input, CancellationToken ct)
    {
        await db.RunScoped(gate, tenantId, "documents.edit", CanEdit, _ => Task.FromResult(true), ct);
        if (input.Content is not { Length: >= 8 and <= 524288 } || input.Format is not ("png" or "pdf") ||
            !UploadRules.Matches(input.Format, input.Content)) throw Invalid();
        await RequireClean(input.Content, ct);
        return await db.RunScoped(gate, tenantId, "documents.edit", CanEdit, async actor =>
        {
            if (string.IsNullOrWhiteSpace(input.Attribution) || input.Attribution.Length > 180 || input.Attribution.Any(char.IsControl) ||
                string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 140 || !char.IsAsciiLetterOrDigit(input.Name[0]) ||
                input.Name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or ' ' or '-' or '_')) ||
                !input.Name.EndsWith("." + input.Format, StringComparison.OrdinalIgnoreCase)) throw Invalid();
            var file = new ArticleFile(tenantId, Guid.CreateVersion7(), variantId, input.Name, input.Format!,
                input.Attribution.Trim(), Convert.ToHexStringLower(SHA256.HashData(input.Content)), input.Content,
                actor.UserId, DateTime.UtcNow, null, null);
            db.Add(file);
            await db.SaveChangesAsync(ct);
            await db.Entry(file).ReloadAsync(ct);
            return new ArticleMedia(file.Id, variantId, file.Name, file.Format, file.Attribution, file.Digest,
                file.Content.Length, file.OccurredAt);
        }, ct);
    }

    public async Task<ArticleDownload> Read(Guid tenantId, Guid variantId, Guid id, CancellationToken ct)
    {
        var result = await db.RunScoped(gate, tenantId, "documents.read", CanRead, async _ =>
        {
            var file = await Active(tenantId, variantId).AsNoTracking().SingleOrDefaultAsync(f => f.Id == id, ct) ?? throw Missing();
            if (file.Digest != Convert.ToHexStringLower(SHA256.HashData(file.Content))) throw Conflict();
            return new ArticleDownload(file.Name, file.Format == "png" ? "image/png" : "application/pdf", file.Content);
        }, ct);
        await RequireClean(result.Content, ct);
        return result;
    }

    public Task Withdraw(Guid tenantId, Guid variantId, Guid id, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "documents.edit", CanEdit, async actor =>
        {
            var changed = await Active(tenantId, variantId).Where(f => f.Id == id)
                .ExecuteUpdateAsync(set => set.SetProperty(f => f.WithdrawnAt, DateTime.UtcNow)
                    .SetProperty(f => f.WithdrawnBy, actor.UserId), ct);
            if (changed != 1) throw Missing();
            return changed;
        }, ct);
}
