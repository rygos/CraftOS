using CraftOS.Catalog.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

public sealed partial class CatalogService
{
    private async Task<AssemblyGraph> LoadGraph(Guid tenantId, Guid root, CancellationToken ct)
    {
        var nodes = new Dictionary<Guid, AssemblyNode>();
        Guid[] next = [root];
        var remaining = AssemblyRules.PartLimit;
        var depth = 0;
        while (next.Length > 0)
        {
            if (++depth > AssemblyRules.DepthLimit || next.Length + nodes.Count > AssemblyRules.EditionLimit)
                throw Conflict();
            var entries = await (from v in VersionsFor(tenantId)
                                 join h in Heads(tenantId) on v.AssemblyId equals h.Id
                                 where next.Contains(v.Id)
                                 select new { Head = h, Version = v }).AsNoTracking().ToArrayAsync(ct);
            if (entries.Length != next.Length) throw Missing();
            var parts = await db.Set<AssemblyPart>().AsNoTracking().Where(p => p.TenantId == tenantId &&
                next.Contains(p.EditionId)).OrderBy(p => p.EditionId).ThenBy(p => p.Position).Take(remaining + 1).ToArrayAsync(ct);
            remaining -= parts.Length;
            if (remaining < 0) throw Conflict();
            var grouped = parts.ToLookup(p => p.EditionId);
            var samples = (await db.Set<TimeSample>().AsNoTracking().Where(t => t.TenantId == tenantId &&
                next.Contains(t.EditionId)).OrderBy(t => t.Position).ToArrayAsync(ct)).ToLookup(t => t.EditionId);
            foreach (var entry in entries)
            {
                if (entry.Version.Rule != AssemblyRules.Rule) throw Conflict();
                var id = entry.Version.Id;
                nodes.Add(id, new AssemblyNode(Summary(entry.Head, entry.Version), grouped[id].ToArray(), samples[id].ToArray()));
            }
            next = parts.Where(p => p.ChildEditionId.HasValue).Select(p => p.ChildEditionId!.Value)
                .Where(id => !nodes.ContainsKey(id)).Distinct().ToArray();
        }

        var ids = nodes.Keys.ToArray();
        var materials = await (from part in db.Set<AssemblyPart>()
                               join v in Variants(tenantId) on part.VariantId equals v.Id
                               join p in Products(tenantId) on v.ProductId equals p.Id
                               join b in db.Set<PriceBasis>() on v.Id equals b.VariantId
                               join pack in db.Set<PackUnit>() on new { v.Id, Code = part.Pack } equals
                                   new { Id = pack.VariantId, pack.Code }
                               where part.TenantId == tenantId && b.TenantId == tenantId && pack.TenantId == tenantId
                                   && ids.Contains(part.EditionId)
                               select new { v.Id, p.Number, ProductName = p.Name, v.Code, v.Name, v.Retired, b.Unit, Pack = pack.Code, pack.Factor })
            .Distinct().ToArrayAsync(ct);
        return new AssemblyGraph(nodes, materials.ToDictionary(m => (m.Id, m.Pack),
            m => new AssemblyMaterial(new ProductLink(m.Id, m.Number, m.Code, m.Name, m.Retired), m.Unit, m.Pack, m.Factor, m.ProductName)));
    }

    private async Task<AssemblyView> AssemblyDetail(AssemblyVersion edition, bool publishing, CancellationToken ct)
    {
        var graph = await LoadGraph(edition.TenantId, edition.Id, ct);
        if (publishing)
        {
            var result = AssemblyRules.Expand(graph, edition.Id, 1m);
            if (result.Materials.Any(row => row.Variant.Retired)) throw Conflict();
            var linked = graph.Nodes.Values.Select(n => n.Row.VariantId).OfType<Guid>().Distinct().ToArray();
            if (linked.Length > 0 && await Variants(edition.TenantId).AnyAsync(v => linked.Contains(v.Id) && v.Retired, ct))
                throw Conflict();
        }
        var root = graph.Nodes[edition.Id];
        var parts = root.Parts.Select(p => p.ChildEditionId is Guid id
            ? new PartView(AssemblyRules.Text(p.Quantity), null, null, graph.Nodes[id].Row)
            : new PartView(AssemblyRules.Text(p.Quantity), graph.Materials[(p.VariantId!.Value, p.Pack!)].Variant, p.Pack, null));
        var samples = root.Samples.Select(s => new MeasuredTime(AssemblyRules.Text(s.Quantity), AssemblyRules.Text(s.Minutes)));
        var average = root.Row.Kind == "service" ? AssemblyRules.Text(AssemblyRules.Average(root.Samples)) : null;
        var appliesTo = root.Row.VariantId is Guid variantId ? await Link(edition.TenantId, variantId, ct) : null;
        return new AssemblyView(root.Row, edition.Reason, edition.OccurredAt, edition.Rule,
            parts.ToArray(), samples.ToArray(), average, appliesTo);
    }
}
