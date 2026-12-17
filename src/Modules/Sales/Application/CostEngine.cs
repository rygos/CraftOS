using CraftOS.Catalog.Contracts.V1;
using CraftOS.Sales.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Sales.CostMath;

namespace CraftOS.Sales;

public sealed class CostEngine(IAssemblies assemblies, ICatalogPricing prices)
{
    public async Task<CalculationView> Evaluate(Guid tenantId, Guid actorId, RunCalculation input,
        PolicyView policy, CancellationToken ct)
    {
        Validate(input);
        if (input.PolicyRevision != policy.Revision) throw Conflict();
        var issues = new List<CostIssue>();
        var positions = new List<Position>();
        string? reference = null;
        try
        {
            var manual = input.Items ?? [];
            for (var i = 0; i < manual.Length; i++)
            {
                var item = Manual(manual[i], i + 1, policy, issues);
                if (item != null) positions.Add(item);
            }
            if (input.Standard is { } source)
            {
                if (source.AssemblyId == Guid.Empty || source.EditionId == Guid.Empty) throw Invalid();
                if (source.Rate is not null) Positive(source.Rate);
                if (string.IsNullOrWhiteSpace(source.Quantity))
                    issues.Add(new(manual.Length + 1, "quantity", "Standardleistung"));
                else
                {
                    var expanded = await assemblies.Resolve(tenantId, source.AssemblyId,
                        new(source.EditionId, source.Quantity), ct);
                    if (expanded.Root.Id != source.AssemblyId || expanded.Root.EditionId != source.EditionId)
                        throw Conflict();
                    reference = $"{expanded.Root.Number} · Fassung {expanded.Root.Revision} · {expanded.Quantity} {expanded.Root.Unit}";
                    await AddStandard(tenantId, expanded, source, input.PriceDate, policy, positions, issues, ct);
                }
            }

            var id = Guid.CreateVersion7();
            if (issues.Count > 0)
                return new(id, actorId, DateTime.UtcNow, Rule, "incomplete", policy, input, [], null, issues.ToArray(), reference);
            var (items, totals, eligible) = Sum(positions, policy, input.Terms!);
            return new(id, actorId, DateTime.UtcNow, Rule, eligible ? "eligible" : "under-margin",
                policy, input, items, totals, [], reference);
        }
        catch (OverflowException) { throw Invalid(); }
    }

    private async Task AddStandard(Guid tenantId, AssemblyTotals expanded, StandardWork source, DateOnly date,
        PolicyView policy, List<Position> positions, List<CostIssue> issues, CancellationToken ct)
    {
        if (positions.Count + expanded.Materials.Length + expanded.Services.Length > 100) throw Invalid();
        var index = positions.Count;
        foreach (var material in expanded.Materials)
        {
            index++;
            var variant = material.Variant;
            var name = variant.Code == "STD"
                ? $"{material.ProductName} · {variant.Number}"
                : $"{material.ProductName} · {variant.Number} · {variant.Code} · {variant.Name}";
            if (variant.Retired)
            {
                issues.Add(new(index, "retired", name));
                continue;
            }
            var comparison = await prices.Compare(tenantId, variant.Id, "purchase", date, ct);
            if (comparison.Items.FirstOrDefault() is not { } price)
            {
                issues.Add(new(index, "price", name));
                continue;
            }
            if (price.Currency != policy.Currency || price.Unit != material.Unit || price.VariantId != variant.Id ||
                price.ValidFrom > date || price.Kind != "purchase")
            {
                issues.Add(new(index, "basis", name));
                continue;
            }
            var quantity = Positive(material.Quantity, 6, 10000000000m);
            var divisor = Positive(price.BaseQuantity, 6);
            var amount = Positive(price.NetAmount, 10);
            var cost = Round(amount * quantity / divisor);
            positions.Add(new("material", name, material.Unit, quantity, divisor, amount, null, null, cost, cost,
                new(price.Id, variant.Id, price.Supplier, price.Revision, price.ValidFrom)));
        }
        foreach (var service in expanded.Services)
        {
            var minutes = Positive(service.Minutes, 12, 10000000000m);
            positions.Add(Labor(policy, service.Service.Name, minutes / 60m, source.Rate));
        }
    }

    public static EstimateView External(CalculationView source)
    {
        if (source.State != "eligible" || source.Totals is null || source.Issues.Length > 0) throw Conflict();
        var assumptions = new List<string>
        {
            "Alle Positionen gelten für die angegebenen Mengen. Preise sind netto und enthalten keine Umsatzsteuer.",
            "Der tatsächliche Aufwand kann abweichen. Dieser Voranschlag löst keinen Auftrag aus."
        };
        if (source.StandardReference != null) assumptions.Add("Leistungsgrundlage · " + source.StandardReference);
        var items = source.Lines.Where(l => l.Kind != "overhead")
            .Select(l => new EstimateLine(l.Name, l.Unit, l.Quantity, l.Net)).ToArray();
        return new(source.Id, source.Input.Title!.Trim(), "Unverbindlicher Kostenvoranschlag", source.Input.PriceDate,
            source.Policy.Currency, source.Totals.Net, items, assumptions.ToArray());
    }
}
