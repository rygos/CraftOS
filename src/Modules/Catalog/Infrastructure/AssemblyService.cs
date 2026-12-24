using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

public sealed partial class CatalogService : IAssemblies
{
    private Task<T> AssemblyScope<T>(Guid tenantId, bool write, Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, write ? "catalog.edit" : "catalog.read",
            a => CanRead(a) && a.Can("catalog.assemblies.read") && (!write ||
                a.Can("catalog.assemblies.edit") || a.Can("catalog.installation.edit")), async actor =>
            {
                await db.Database.ExecuteSqlRawAsync("""
                    SELECT set_config('craftos.assembly_scope','read',true), set_config('craftos.price_scope','units',true)
                    """, ct);
                return await action(actor);
            }, ct);

    private async Task AuthorizeAssembly(ModuleActor actor, string kind, CancellationToken ct)
    {
        if (kind is not ("service" or "kit" or "package")) throw Invalid();
        var service = kind == "service";
        if (!actor.Can(service ? "catalog.installation.edit" : "catalog.assemblies.edit")) throw Forbidden();
        var scope = service ? "measure" : "compose";
        await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.assembly_scope',{scope},true)", ct);
    }

    private IQueryable<AssemblyHead> Heads(Guid tenantId) => db.Set<AssemblyHead>().Where(h => h.TenantId == tenantId);
    private IQueryable<AssemblyVersion> VersionsFor(Guid tenantId) =>
        db.Set<AssemblyVersion>().Where(v => v.TenantId == tenantId);

    private static AssemblyRow Summary(AssemblyHead head, AssemblyVersion edition) =>
        new(head.Id, edition.Id, head.Number, edition.Name, head.Kind, head.Unit, edition.Revision, head.VariantId);

    private async Task<AssemblyHead> Head(Guid tenantId, Guid id, CancellationToken ct) =>
        await Heads(tenantId).SingleOrDefaultAsync(h => h.Id == id, ct) ?? throw Missing();

    private async Task<AssemblyVersion> Version(Guid tenantId, Guid id, Guid? editionId, CancellationToken ct)
    {
        var query = VersionsFor(tenantId).Where(v => v.AssemblyId == id);
        if (editionId is Guid edition) query = query.Where(v => v.Id == edition);
        return await query.OrderByDescending(v => v.Revision).FirstOrDefaultAsync(ct) ?? throw Missing();
    }

    public Task<AssemblyPage> List(Guid tenantId, string? number, Guid? after, CancellationToken ct) =>
        AssemblyScope(tenantId, false, async actor =>
        {
            var heads = Heads(tenantId);
            if (number != null)
            {
                var key = CatalogRules.Number(number);
                heads = heads.Where(h => h.Number == key);
            }
            if (after is Guid cursor) heads = heads.Where(h => h.Id.CompareTo(cursor) > 0);
            var versions = VersionsFor(tenantId);
            var rows = await (from h in heads
                              from v in versions.Where(v => v.AssemblyId == h.Id).OrderByDescending(v => v.Revision).Take(1)
                              orderby h.Id
                              select new AssemblyRow(h.Id, v.Id, h.Number, v.Name, h.Kind, h.Unit, v.Revision, h.VariantId))
                .Take(26).ToArrayAsync(ct);
            return new AssemblyPage(rows.Take(25).ToArray(), rows.Length > 25 ? rows[24].Id : null,
                actor.Can("catalog.assemblies.edit"), actor.Can("catalog.installation.edit"));
        }, ct);

    public Task<AssemblyView> Read(Guid tenantId, Guid id, Guid? editionId, CancellationToken ct) =>
        AssemblyScope(tenantId, false, async _ =>
            await AssemblyDetail(await Version(tenantId, id, editionId, ct), false, ct), ct);

    public Task<VersionPage> Versions(Guid tenantId, Guid id, long? beforeRevision, CancellationToken ct) =>
        AssemblyScope(tenantId, false, async _ =>
        {
            if (beforeRevision <= 0) throw Invalid();
            var head = await Head(tenantId, id, ct);
            var query = VersionsFor(tenantId).Where(v => v.AssemblyId == id);
            if (beforeRevision is long cursor) query = query.Where(v => v.Revision < cursor);
            var page = await query.OrderByDescending(v => v.Revision).Take(26).ToArrayAsync(ct);
            return new VersionPage(page.Take(25).Select(v => Summary(head, v)).ToArray(), page.Length > 25 ? page[24].Revision : null);
        }, ct);

    public Task<AssemblyView> Create(Guid tenantId, NewAssembly input, CancellationToken ct) =>
        AssemblyScope(tenantId, true, async actor =>
        {
            var kind = input.Kind ?? throw Invalid();
            await AuthorizeAssembly(actor, kind, ct);
            return await CreateNumberedAssembly(tenantId, input, actor, ct);
        }, ct);

    public Task<AssemblyView> Revise(Guid tenantId, Guid id, ReviseAssembly input, CancellationToken ct) =>
        AssemblyScope(tenantId, true, async actor =>
        {
            var head = await Head(tenantId, id, ct);
            await AuthorizeAssembly(actor, head.Kind, ct);
            var previous = await Version(tenantId, id, null, ct);
            if (input.Revision != previous.Revision) throw Conflict();
            return await WriteVersion(head, checked(previous.Revision + 1), input.Contents, actor, ct);
        }, ct);

    private async Task ValidateAssemblyVariant(Guid tenantId, Guid? variant, string unit, CancellationToken ct)
    {
        if (variant is Guid variantId)
        {
            await PriceVariant(tenantId, variantId, true, ct);
            var basis = await Basis(tenantId, variantId, ct) ?? throw Missing();
            if (basis.Unit != unit) throw Invalid();
        }
    }

    private async Task<AssemblyView> WriteVersion(AssemblyHead head, long revision, AssemblyInput? input,
        ModuleActor actor, CancellationToken ct, DateTime? occurredAt = null)
    {
        if (input is null) throw Invalid();
        var tenantId = actor.TenantId;
        await ValidateAssemblyVariant(tenantId, head.VariantId, head.Unit, ct);
        var version = new AssemblyVersion(tenantId, Guid.CreateVersion7(), head.Id, revision,
            CatalogRules.Text(input.Name, 160), CatalogRules.Text(input.Reason, 160), AssemblyRules.Rule,
            actor.UserId, occurredAt ?? DateTime.UtcNow);
        db.Add(version);
        var parts = input.Parts ?? [];
        var samples = input.Samples ?? [];
        if (head.Kind == "service")
        {
            if (parts.Length != 0 || samples.Length is < 1 or > 50) throw Invalid();
            for (var index = 0; index < samples.Length; index++)
            {
                var sample = samples[index] ?? throw Invalid();
                db.Add(new TimeSample(tenantId, version.Id, index + 1, AssemblyRules.Quantity(sample.Quantity),
                    AssemblyRules.Minutes(sample.Minutes)));
            }
        }
        else
        {
            if (parts.Length is < 1 or > 100 || samples.Length != 0) throw Invalid();
            await AddParts(tenantId, version.Id, parts, ct);
        }

        await db.SaveChangesAsync(ct);
        await db.Entry(version).ReloadAsync(ct);
        // Validate the entire pinned graph before committing any of this edition.
        return await AssemblyDetail(version, true, ct);
    }

    private async Task AddParts(Guid tenantId, Guid editionId, PartInput[] input, CancellationToken ct)
    {
        if (input.Any(p => p is null || (p.VariantId == null) == (p.ChildEditionId == null) ||
            (p.VariantId == null) != (p.Pack == null))) throw Invalid();
        var children = input.Where(p => p.ChildEditionId.HasValue).Select(p => p.ChildEditionId!.Value).Distinct().ToArray();
        if (children.Length > 0 && await VersionsFor(tenantId).CountAsync(v => children.Contains(v.Id), ct) != children.Length)
            throw Missing();
        var ids = input.Where(p => p.VariantId.HasValue).Select(p => p.VariantId!.Value).Distinct().ToArray();
        var packs = ids.Length == 0 ? [] : await db.Set<PackUnit>().Where(p =>
            p.TenantId == tenantId && ids.Contains(p.VariantId)).ToArrayAsync(ct);
        var keys = packs.Select(p => (p.VariantId, p.Code)).ToHashSet();
        for (var index = 0; index < input.Length; index++)
        {
            var item = input[index];
            var pack = item.Pack is null ? null : PricingRules.Code(item.Pack);
            if (item.VariantId is Guid id && !keys.Contains((id, pack!))) throw Missing();
            db.Add(new AssemblyPart(tenantId, editionId, index + 1, AssemblyRules.Quantity(item.Quantity),
                item.VariantId, pack, item.ChildEditionId));
        }
    }

    public Task<AssemblyTotals> Resolve(Guid tenantId, Guid id, ResolveAssembly input, CancellationToken ct) =>
        AssemblyScope(tenantId, false, async _ =>
        {
            var edition = await Version(tenantId, id, input.EditionId, ct);
            var count = AssemblyRules.Quantity(input.Quantity);
            var graph = await LoadGraph(tenantId, edition.Id, ct);
            return AssemblyRules.Expand(graph, edition.Id, count);
        }, ct);
}
