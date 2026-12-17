using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Documents;

public sealed partial class DocumentService
{
    private sealed record WordMatch(Guid Id, Guid VersionId, long Version, string Title, string Source,
        string Excerpt, Guid CustomerId, Guid? PropertyId, Guid? ProjectId, Guid? EquipmentId);

    // Pre-existing TXT originals live in object storage. Only fetch them after the normal link checks.
    private async Task IndexEarlierFiles(Guid tenantId, CancellationToken ct)
    {
        var cursor = Guid.Empty;
        while (true)
        {
            var batch = await Scope(tenantId, "dms.read", actor =>
                Items(actor).AsNoTracking().Where(i => i.Record.Id.CompareTo(cursor) > 0 &&
                    i.Version.State == "ready" && i.Version.Format == "txt" &&
                    !db.Set<SearchSegment>().Any(s => s.TenantId == tenantId && s.VersionId == i.Version.Id))
                    .OrderBy(i => i.Record.Id).Take(32).ToArrayAsync(ct), ct);
            foreach (var item in batch)
            {
                if (await targets.Describe(tenantId, Links(item.Record), false, ct) == null) continue;
                var file = item.Version;
                var original = await Download(tenantId, item.Record.Id, ct, file.Id);
                await Scope(tenantId, "dms.read", async actor =>
                {
                    var current = await Get(actor, item.Record.Id, ct);
                    if (current.Version.Id != file.Id || current.Version.State != "ready" ||
                        current.Version.Digest != file.Digest) throw Conflict();
                    if (await db.Set<SearchSegment>().AnyAsync(s => s.TenantId == tenantId && s.VersionId == file.Id, ct))
                        return false;
                    await db.Database.ExecuteSqlRawAsync(
                        "SELECT set_config('craftos.search_backfill','verified',true)", ct);
                    db.AddRange(SearchSegment.Split(tenantId, file.Id, file.Digest, original.Content));
                    await db.SaveChangesAsync(ct);
                    return true;
                }, ct);
            }
            if (batch.Length < 32) return;
            cursor = batch[^1].Record.Id;
        }
    }

    private Task<WordMatch[]> Candidates(ModuleActor actor, string terms, Guid after, CancellationToken ct)
    {
        var team = actor.Can("documents.team.read");
        return db.Database.SqlQuery<WordMatch>($"""
            WITH q AS (SELECT plainto_tsquery('simple', {terms}) AS words),
            matches AS (
                SELECT s.version_id, 1 AS priority, s.position, 'text' AS source, s.content
                FROM documents.search_segment s CROSS JOIN q
                WHERE s.tenant_id = {actor.TenantId} AND to_tsvector('simple', s.content) @@ q.words
                UNION ALL
                SELECT r.version_id, 2, 0, 'ocr', r.content
                FROM documents.recognized_text r CROSS JOIN q
                WHERE r.tenant_id = {actor.TenantId} AND to_tsvector('simple', r.content) @@ q.words
                UNION ALL
                SELECT f.id, 3, 0, 'title', d.title || ' · ' || f.file_name
                FROM documents.file_version f JOIN documents.document_record d
                    ON (d.tenant_id,d.id) = (f.tenant_id,f.document_id) CROSS JOIN q
                WHERE f.tenant_id = {actor.TenantId} AND f.state = 'ready' AND d.id > {after}
                    AND to_tsvector('simple', d.title || ' ' || f.file_name) @@ q.words
            ),
            visible AS (
                SELECT DISTINCT ON (d.id) d.id, f.id AS version_id, f.version, d.title, m.source, m.content,
                    d.customer_id, d.property_id, d.project_id, d.equipment_id
                FROM matches m
                JOIN documents.file_version f ON f.tenant_id = {actor.TenantId} AND f.id = m.version_id
                JOIN documents.file_index i ON (i.tenant_id,i.version_id) = (f.tenant_id,f.id)
                JOIN documents.document_record d ON (d.tenant_id,d.id) = (f.tenant_id,f.document_id)
                WHERE d.id > {after} AND f.state = 'ready'
                    AND (d.owner_membership_id = {actor.MembershipId} OR d.responsible_id = {actor.MembershipId}
                        OR (d.team AND {team}))
                    AND NOT EXISTS (SELECT 1 FROM documents.file_version newer
                        WHERE newer.tenant_id = f.tenant_id AND newer.document_id = f.document_id
                            AND newer.state = 'ready' AND newer.version > f.version)
                ORDER BY d.id, m.priority, m.position LIMIT 64
            )
            SELECT id AS "Id", version_id AS "VersionId", version AS "Version", title AS "Title", source AS "Source",
                left(ts_headline('simple', content, q.words,
                    'StartSel="»", StopSel="«", MinWords=6, MaxWords=18, MaxFragments=1'), 280) AS "Excerpt",
                customer_id AS "CustomerId", property_id AS "PropertyId", project_id AS "ProjectId",
                equipment_id AS "EquipmentId"
            FROM visible CROSS JOIN q ORDER BY id
            """).ToArrayAsync(ct);
    }

    public async Task<DocumentMatches> Search(Guid tenantId, string terms, int skip, int take, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(terms) || terms.Length > 120 || skip < 0 || take is < 0 or > 20) throw Invalid();
        await IndexEarlierFiles(tenantId, ct);
        var page = new List<DocumentMatch>();
        var total = 0;
        var after = Guid.Empty;
        while (true)
        {
            var rows = await Scope(tenantId, "dms.read", actor => Candidates(actor, terms, after, ct), ct);
            foreach (var row in rows)
            {
                var links = new DocumentLinks(row.CustomerId, row.PropertyId, row.ProjectId, row.EquipmentId);
                if (await targets.Describe(tenantId, links, false, ct) == null) continue;
                if (total >= skip && page.Count < take)
                    page.Add(new(row.Id, row.Title, row.VersionId, row.Version, row.Source, row.Excerpt));
                total++;
            }
            if (rows.Length < 64) break;
            after = rows[^1].Id;
        }
        foreach (var match in page)
        {
            var current = await Read(tenantId, match.Id, ct);
            if (current.File.Id != match.VersionId || current.File.State != "ready") throw Conflict();
        }
        return new(total, page.ToArray());
    }
}
