using System.Globalization;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public static class ProjectAnalysis
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private static CustomerException Invalid() => new(CustomerError.Invalid);
    private sealed record Line(string Metric, string? Material, string Unit);

    public static string Number(string? input, bool money)
    {
        if (input is not { Length: > 0 and <= 24 } || input[0] == '.' || input[^1] == '.' ||
            input.Any(c => !char.IsAsciiDigit(c) && c != '.') ||
            input.IndexOf('.') is var dot && dot >= 0 && input.Length - dot - 1 > (money ? 2 : 6) ||
            !decimal.TryParse(input, NumberStyles.AllowDecimalPoint, Culture, out var value) ||
            value > 999999999999999m) throw Invalid();
        return Format(value, money);
    }

    private static string Format(decimal amount, bool money) => amount.ToString(money ? "F2" : "0.######", Culture);
    private static decimal Value(string amount) => decimal.Parse(amount, Culture);

    public static ProjectResult Calculate(Guid[] packages, ProjectValue[] source, bool time, bool costs)
    {
        var visible = source.Where(v => v.Metric switch
        {
            "time" => time,
            "cost" => costs,
            "material" => true,
            _ => throw Invalid()
        }).ToArray();
        var byPackage = visible.ToLookup(v => v.PackageId);
        if (byPackage.Count > packages.Length || byPackage.Select(g => g.Key).Except(packages).Any() ||
            packages.Distinct().Count() != packages.Length) throw Invalid();

        var results = packages.Select(id =>
        {
            var groups = byPackage[id].ToLookup(v => new Line(v.Metric, v.Material, v.Unit));
            var lines = new List<Line>();
            if (time) lines.Add(new("time", null, "H"));
            var materials = groups.Select(g => g.Key).Where(k => k.Metric == "material")
                .OrderBy(k => k.Material, StringComparer.Ordinal).ThenBy(k => k.Unit, StringComparer.Ordinal).ToArray();
            if (materials.Length == 0) lines.Add(new("material", null, ""));
            else lines.AddRange(materials);
            if (costs) lines.Add(new("cost", null, "EUR"));
            return new PackageResult(id, lines.Select(k => Compare(k, groups[k].ToArray())).ToArray());
        }).ToArray();

        // Missing readings stay missing in the project totals as well. Unlike units never enter the same sum.
        var totals = results.SelectMany(p => p.Measures).GroupBy(m => new Line(m.Metric, m.Material, m.Unit))
            .Select(g =>
            {
                decimal? Sum(Func<ProjectMeasure, string?> field) =>
                    g.Any(m => field(m) == null) ? null : g.Sum(m => Value(field(m)!));
                return Measure(g.Key, Sum(m => m.Planned), Sum(m => m.Actual), g.Sum(m => m.Pending),
                    g.SelectMany(m => m.Sources).ToArray());
            }).ToArray();
        return new(totals, results);
    }

    private static ProjectMeasure Compare(Line key, ProjectValue[] values)
    {
        var plan = values.Where(v => v.Stage == "plan").ToArray();
        var actual = values.Where(v => v.Stage == "actual").ToArray();
        var pending = actual.Count(v => v.ApprovedBy == null);
        return Measure(key, plan.Length == 0 ? null : plan.Sum(v => Value(v.Amount)),
            actual.Length == 0 || pending > 0 ? null : actual.Sum(v => Value(v.Amount)),
            pending, values.Select(v => v.Id).ToArray());
    }

    private static ProjectMeasure Measure(Line key, decimal? plan, decimal? actual, int pending, Guid[] sources)
    {
        string? Amount(decimal? n) => n.HasValue ? Format(n.Value, key.Metric == "cost") : null;
        return new(key.Metric, key.Material, key.Unit, Amount(plan), Amount(actual), Amount(actual - plan), pending, sources);
    }
}
