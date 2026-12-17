using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Documents;

public sealed partial class DocumentService(DocumentsDbContext db, ITenantGate gate, IDocumentTargets targets,
    IUploadScanner scanner, IDocumentObjects objects, IDocumentProcessor processor, TimeProvider time) : IDocuments
{
    private sealed record Item
    {
        public required DocumentRecord Record { get; init; }
        public required StoredVersion Version { get; init; }
    }

    private sealed record Notice
    {
        public required ReviewNotice Message { get; init; }
        public required DocumentRecord Record { get; init; }
    }

    private Task<T> Scope<T>(Guid tenantId, string operation, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, operation, a =>
            a.Can("crm.customers.read") && a.Can("documents.files.read") && (operation switch
            {
                "dms.add" or "dms.scan" => a.Can("documents.files.edit"),
                "dms.classify" => a.Can("documents.classify"),
                "dms.read" or "dms.complete" => true,
                _ => false
            }), async actor =>
            {
                var team = actor.Can("documents.team.read") ? "yes" : "no";
                await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.dms_team',{team},true)", ct);
                return await action(actor);
            }, ct);

    private IQueryable<DocumentRecord> Records(ModuleActor actor)
    {
        var team = actor.Can("documents.team.read");
        return db.Set<DocumentRecord>().Where(r => r.TenantId == actor.TenantId &&
            (r.OwnerMembershipId == actor.MembershipId || r.ResponsibleId == actor.MembershipId || (r.Team && team)));
    }

    private IQueryable<StoredVersion> Versions(Guid tenantId) =>
        db.Set<StoredVersion>().Where(v => v.TenantId == tenantId);

    private IQueryable<Item> Items(ModuleActor actor, bool newest = false) =>
        from r in Records(actor)
        from f in Versions(actor.TenantId).Where(v => v.DocumentId == r.Id)
            .OrderByDescending(v => !newest && v.State == "ready").ThenByDescending(v => v.Version).Take(1)
        where f.State == "ready" || r.OwnerMembershipId == actor.MembershipId
        select new Item { Record = r, Version = f };

    private static DocumentLinks Links(DocumentRecord row) =>
        new(row.CustomerId, row.PropertyId, row.ProjectId, row.EquipmentId);

    private static FileEntry FileView(StoredVersion file) => new(file.Id, file.Version, file.FileName,
        file.Format, file.Size, file.State, file.CheckedAt, file.State == "ready" ? file.Digest : null,
        file.ParentId, file.Reason);

    private static DocumentEntry View(ModuleActor actor, Item item)
    {
        var r = item.Record;
        var f = item.Version;
        var ready = f.State == "ready";
        var owner = r.OwnerMembershipId == actor.MembershipId;
        var assigned = r.ResponsibleId == actor.MembershipId;
        return new(r.Id, Links(r), r.Title, r.Team, r.Revision, r.Category, r.DocumentDate, r.DueOn,
            r.CompletedAt.HasValue, assigned, r.CreatedAt,
            FileView(f),
            ready && owner && !r.Incoming && r.CompletedAt == null && actor.Can("documents.classify"),
            owner && actor.Can("documents.files.edit") && f.State is "pending" or "unavailable",
            ready && assigned && !r.Incoming && r.Category != null && r.CompletedAt == null,
            ready && owner && actor.Can("documents.files.edit"), r.Incoming);
    }

    private async Task<Item> Get(ModuleActor actor, Guid id, CancellationToken ct, bool newest = false) =>
        await Items(actor, newest).SingleOrDefaultAsync(i => i.Record.Id == id, ct) ?? throw Missing();

    public async Task<DocumentEntry> Read(Guid tenantId, Guid id, CancellationToken ct, bool intake = false)
    {
        var entry = await Scope(tenantId, "dms.read", async actor => View(actor, await Get(actor, id, ct, intake)), ct);
        var labels = await targets.Describe(tenantId, entry.Links, false, ct) ?? throw Missing();
        return entry with { Labels = labels };
    }

    public async Task<DocumentPage> List(Guid tenantId, Guid? customerId, Guid? propertyId, Guid? projectId,
        Guid? equipmentId, string? subject, bool intake, Guid? after, CancellationToken ct)
    {
        if (subject != null && (string.IsNullOrWhiteSpace(subject) || subject.Length > 160 || subject.Any(char.IsControl) || intake))
            throw Invalid();
        var title = subject?.Trim().ToUpperInvariant();
        // Only a visible result may become a public cursor, including across sparse batches.
        var result = new List<DocumentEntry>();
        var decisions = new Dictionary<DocumentLinks, DocumentLabels?>();
        while (true)
        {
            var batch = await Scope(tenantId, "dms.read", async actor =>
            {
                var query = Items(actor, intake).AsNoTracking();
                if (intake)
                    query = query.Where(i => i.Record.OwnerMembershipId == actor.MembershipId && i.Version.State != "ready");
                else
                    query = query.Where(i => i.Version.State == "ready" && db.Set<FileIndex>().Any(index =>
                        index.TenantId == tenantId && index.VersionId == i.Version.Id &&
                        (title == null || index.Subject == title)));
                if (customerId is Guid customer) query = query.Where(i => i.Record.CustomerId == customer);
                if (propertyId is Guid property) query = query.Where(i => i.Record.PropertyId == property);
                if (projectId is Guid project) query = query.Where(i => i.Record.ProjectId == project);
                if (equipmentId is Guid equipment) query = query.Where(i => i.Record.EquipmentId == equipment);
                if (after is Guid cursor) query = query.Where(i => i.Record.Id.CompareTo(cursor) > 0);
                var rows = await query.OrderBy(i => i.Record.Id).Take(32).ToArrayAsync(ct);
                return new DocumentPage(rows.Select(r => View(actor, r)).ToArray(), null, actor.Can("documents.files.edit"),
                    actor.Can("documents.classify"), actor.Can("documents.team.read"),
                    actor.Can("crm.properties.read") && actor.Can("assets.components.read") && actor.Can("catalog.products.read"));
            }, ct);
            foreach (var row in batch.Items)
            {
                if (!decisions.TryGetValue(row.Links, out var labels))
                    decisions[row.Links] = labels = await targets.Describe(tenantId, row.Links, false, ct);
                if (labels == null) continue;
                if (result.Count == 25) return batch with { Items = result.ToArray(), Next = result[^1].Id };
                result.Add(row with { Labels = labels });
            }
            if (batch.Items.Length < 32) return batch with { Items = result.ToArray() };
            after = batch.Items[^1].Id;
        }
    }

    public async Task<ReminderPage> Reminders(Guid tenantId, Guid? after, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var results = new List<ReminderEntry>();
        while (true)
        {
            var batch = await Scope(tenantId, "dms.read", async actor =>
            {
                var query = from r in Records(actor)
                            join m in db.Set<ReviewNotice>() on new { r.TenantId, DocumentId = r.Id, r.Revision }
                                equals new { m.TenantId, m.DocumentId, m.Revision }
                            where m.ResponsibleId == actor.MembershipId && r.ResponsibleId == actor.MembershipId
                                  && r.CompletedAt == null && m.DueOn <= today && r.DueOn == m.DueOn
                            select new Notice { Message = m, Record = r };
                if (after is Guid cursor) query = query.Where(n => n.Message.Id.CompareTo(cursor) > 0);
                return await query.AsNoTracking().OrderBy(n => n.Message.Id).Take(32).ToArrayAsync(ct);
            }, ct);
            foreach (var notice in batch)
            {
                if (await targets.Describe(tenantId, Links(notice.Record), false, ct) == null) continue;
                if (results.Count == 25) return new(results.ToArray(), results[^1].Id);
                var m = notice.Message;
                results.Add(new(m.Id, m.DocumentId, m.DueOn));
            }
            if (batch.Length < 32) return new(results.ToArray(), null);
            after = batch[^1].Message.Id;
        }
    }
}
