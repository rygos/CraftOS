using System.Globalization;
using CraftOS.Catalog.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

internal sealed record AssemblyMaterial(ProductLink Variant, string Unit, string Pack, decimal Factor, string? ProductName = null);
internal sealed record AssemblyNode(AssemblyRow Row, AssemblyPart[] Parts, TimeSample[] Samples);
internal sealed record AssemblyGraph(Dictionary<Guid, AssemblyNode> Nodes,
    Dictionary<(Guid VariantId, string Pack), AssemblyMaterial> Materials);

internal static class AssemblyRules
{
    internal const string Rule = "assembly-v1";
    internal const int DepthLimit = 12;
    internal const int EditionLimit = 256;
    internal const int PartLimit = 4096;
    private const decimal Maximum = 9_999_999_999.999999m;

    internal static decimal Quantity(string? input) => PricingRules.Factor(input);

    internal static decimal Minutes(string? input)
    {
        if (input is null || input.IndexOf('.') is var dot && dot >= 0 && input.Length - dot - 1 > 4)
            throw Invalid();
        return Quantity(input);
    }

    internal static decimal Average(TimeSample[] samples)
    {
        if (samples.Length == 0) throw Invalid();
        var quantity = samples.Sum(s => s.Quantity);
        if (quantity <= 0m) throw Invalid();
        return samples.Sum(s => s.Minutes) / quantity;
    }

    internal static string Text(decimal value) => decimal.Round(value, 12, MidpointRounding.ToEven)
        .ToString("0.############", CultureInfo.InvariantCulture);

    private static decimal Exact(decimal amount)
    {
        if (amount <= 0m || amount > Maximum || decimal.Round(amount, 6) != amount) throw Invalid();
        return amount;
    }

    internal static AssemblyTotals Expand(AssemblyGraph graph, Guid editionId, decimal quantity)
    {
        var path = new HashSet<Guid>();
        var outputs = new HashSet<Guid>();
        var materials = new Dictionary<Guid, (AssemblyMaterial Item, decimal Amount)>();
        var labor = new Dictionary<Guid, decimal>();
        var remaining = PartLimit;

        void Visit(Guid id, decimal count)
        {
            if (!graph.Nodes.TryGetValue(id, out var node)) throw Missing();
            // The same business item may not occur twice on a path, even via an older edition.
            if (path.Count >= DepthLimit || !path.Add(node.Row.Id)) throw Conflict();
            if (node.Row.Kind == "service")
            {
                labor[id] = Exact(labor.GetValueOrDefault(id) + count);
            }
            else
            {
                var output = node.Row.VariantId;
                if (output.HasValue && !outputs.Add(output.Value)) throw Conflict();
                foreach (var part in node.Parts)
                {
                    if (--remaining < 0) throw Conflict();
                    var amount = Exact(count * part.Quantity);
                    if (part.ChildEditionId is Guid child)
                    {
                        Visit(child, amount);
                        continue;
                    }
                    if (part.VariantId is not Guid variantId || part.Pack is null ||
                        !graph.Materials.TryGetValue((variantId, part.Pack), out var item)) throw Missing();
                    if (outputs.Contains(variantId)) throw Conflict();
                    var baseAmount = Exact(amount * item.Factor);
                    materials[variantId] = (item, Exact(materials.GetValueOrDefault(variantId).Amount + baseAmount));
                }
                if (output.HasValue) outputs.Remove(output.Value);
            }
            path.Remove(node.Row.Id);
        }

        Visit(editionId, Exact(quantity));
        var goods = materials.Values.OrderBy(x => x.Item.Variant.Number, StringComparer.Ordinal)
            .ThenBy(x => x.Item.Variant.Code, StringComparer.Ordinal)
            .Select(x => new MaterialTotal(x.Item.Variant, x.Item.Unit, Text(x.Amount), x.Item.ProductName)).ToArray();
        var services = new List<LaborTotal>();
        var total = 0m;
        foreach (var (id, amount) in labor.OrderBy(pair => graph.Nodes[pair.Key].Row.Number, StringComparer.Ordinal)
                     .ThenBy(pair => graph.Nodes[pair.Key].Row.Revision))
        {
            var service = graph.Nodes[id];
            var average = Average(service.Samples);
            var minutes = average * amount;
            if (minutes > Maximum || total + minutes > Maximum || Text(minutes) == "0") throw Invalid();
            total += minutes;
            services.Add(new LaborTotal(service.Row, Text(amount), Text(average), Text(minutes)));
        }
        return new AssemblyTotals(graph.Nodes[editionId].Row, Text(quantity), goods, services.ToArray(), Text(total), Rule);
    }
}
