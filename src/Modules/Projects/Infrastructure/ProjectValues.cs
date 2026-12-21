using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public sealed partial class OrderRegister
{
    private static WorkEvent Record(WorkState state, ProjectEntry input, ProjectFileAccess rights, Guid actor, DateTime now)
    {
        if (!state.Packages.ContainsKey(input.PackageId)) throw Unknown();
        if (input.Stage is not ("plan" or "actual") || input.Metric is not ("time" or "material" or "cost"))
            throw BadPlan();
        if (!CanSee(rights, input.Metric)) throw Denied();
        if (input.Metric != "material" && input.Material != null) throw BadPlan();
        var material = input.Metric == "material" ? Label(input.Material, 160) : null;
        var unit = Label(input.Unit, 16).ToUpperInvariant();
        if (input.Metric == "time" && unit != "H" || input.Metric == "cost" && unit != "EUR" ||
            input.Metric == "material" && unit == "EUR") throw BadPlan();
        var amount = ProjectAnalysis.Number(input.Amount, input.Metric == "cost");
        var source = Label(input.Source, 160);
        string? correction = null;
        Guid? serviceId = null;
        if (input.Id is Guid id)
        {
            if (!state.Values.TryGetValue(id, out var prior) || prior.PackageId != input.PackageId ||
                !CanSee(rights, prior.Metric)) throw Unknown();
            if (prior.Stage != input.Stage || prior.Metric != input.Metric || prior.CalculationId.HasValue || prior.Purchase != null ||
                prior.ServiceId.HasValue && (!rights.Services || source != prior.Source)) throw Stale();
            correction = Label(input.Correction, 240);
            serviceId = prior.ServiceId;
        }
        else if (input.Correction != null) throw BadPlan();
        UniqueSource(state, input.Id, input.Stage, input.Metric, source);
        var value = new ProjectValue(input.Id ?? Guid.CreateVersion7(), input.PackageId, input.Stage, input.Metric,
            material, unit, amount, source, null, serviceId, actor, now, null, null, correction);
        return new(Values: [value]);
    }

    private static void UniqueSource(WorkState state, Guid? id, string stage, string metric, string source)
    {
        if (state.Values.Values.Any(v => v.Id != id && v.Stage == stage && v.Metric == metric &&
            string.Equals(v.Source, source, StringComparison.OrdinalIgnoreCase))) throw Stale();
    }

    private static WorkEvent FromCalculation(WorkState state, CalculationPlan plan, PlanReferences sources,
        Guid actor, DateTime now)
    {
        if (!state.Packages.ContainsKey(plan.PackageId)) throw Unknown();
        var sheet = sources.Calculation ?? throw Unknown();
        if (sheet.Id != plan.CalculationId || sheet.State != "eligible" || sheet.Policy.Currency != "EUR" ||
            sheet.Totals == null || state.Values.Values.Any(v => v.CalculationId == sheet.Id ||
                v.PackageId == plan.PackageId && v.Stage == "plan")) throw Stale();
        var values = new List<ProjectValue>();
        void Add(string metric, string? name, string unit, string amount, string position)
        {
            var source = $"Kalkulation {sheet.Id:D} · {position}";
            UniqueSource(state, null, "plan", metric, source);
            values.Add(new(Guid.CreateVersion7(), plan.PackageId, "plan", metric, name, unit,
                ProjectAnalysis.Number(amount, metric == "cost"), source, sheet.Id, null, actor, now, null, null, null));
        }
        // The source is the internal cost sheet. Selling price, contribution margin and hourly rates are never copied.
        for (var index = 0; index < sheet.Lines.Length; index++)
        {
            var line = sheet.Lines[index];
            var position = $"Pos. {index + 1}";
            if (line.Kind == "labor") Add("time", null, "H", line.Quantity, position);
            if (line.Kind == "material") Add("material", line.Name, line.Unit.ToUpperInvariant(), line.Quantity, position);
        }
        Add("cost", null, "EUR", sheet.Totals.Costs, "Kosten");
        return new(Values: values.ToArray());
    }

    private static WorkEvent ServiceProgress(WorkState state, ServiceChange change, Guid actor, DateTime now)
    {
        if (!state.Services.TryGetValue(change.ServiceId, out var service)) throw Unknown();
        if (change.Status == "cancelled" && service.Status is "requested" or "awarded")
        {
            if (change.InvoiceNet != null || change.Reference != null) throw BadPlan();
            return new(Service: service with { Status = "cancelled", ChangedAt = now });
        }
        if (change.Status == "awarded" && service.Status == "requested")
        {
            if (change.InvoiceNet != null) throw BadPlan();
            return new(Service: service with { Status = "awarded", ChangedAt = now, Award = Label(change.Reference, 160) });
        }
        if (change.Status != "completed" || service.Status != "awarded") throw Stale();
        var invoice = Label(change.Reference, 160);
        var amount = ProjectAnalysis.Number(change.InvoiceNet, true);
        UniqueSource(state, null, "actual", "cost", invoice);
        var entry = new ProjectValue(Guid.CreateVersion7(), service.PackageId, "actual", "cost", null, "EUR", amount,
            invoice, null, service.Id, actor, now, null, null, null);
        return new(Service: service with { Status = "completed", Invoice = invoice, ChangedAt = now }, Values: [entry]);
    }
}
