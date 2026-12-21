using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public sealed partial class OrderRegister
{
    public async Task RecordCosts(Guid tenant, Guid company, Guid customer, Guid project, PurchasedCost[] costs,
        CancellationToken ct)
    {
        try
        {
            await InFile(tenant, customer, project, "value", async (scope, target) =>
            {
                if (target.CompanyId != company) throw Unknown();
                var state = await LoadFile(tenant, target, ct);
                var rights = Rights(scope, state.Sites.Values.Any(s => !s.Visible(scope)), state.Closure != null);
                if (!rights.Values || !rights.Costs || !rights.Orders) throw Denied();
                var now = clock.GetUtcNow().UtcDateTime;
                var additions = new List<ProjectValue>();
                foreach (var cost in costs)
                {
                    if (state.Values.Values.Any(v => Recorded(v, cost))) continue;
                    if (!state.Packages.TryGetValue(cost.PackageId, out var work) ||
                        work.OrderId != cost.Source.OrderId || !state.Orders.TryGetValue(cost.Source.OrderId, out var order) ||
                        order.Number != cost.Source.OrderNumber) throw Stale();
                    if (cost.PlanId is Guid plan && (!state.Values.TryGetValue(plan, out var entry) ||
                        entry.PackageId != work.Id || entry.Metric != "material" || entry.Stage != "plan" ||
                        entry.Unit != cost.Unit || entry.Amount != cost.Quantity || entry.Material != cost.Material ||
                        entry.Source != cost.PlanSource)) throw Stale();

                    var source = $"Bestellung {cost.Source.PurchaseNumber} · Pos. {cost.Source.Position} · Rechnung {cost.Source.Invoice}";
                    UniqueSource(state, null, "actual", "cost", source);
                    additions.Add(new(Guid.CreateVersion7(), work.Id, "actual", "cost", null, "EUR",
                        ProjectAnalysis.Number(cost.Amount, true), source, null, null, scope.ActorId, now, null, null, null,
                        cost.Source));
                }
                if (additions.Count == 0) return true;
                var content = JsonSerializer.Serialize(new WorkEvent(Values: additions.ToArray()));
                if (content.Length > 8388608) throw BadPlan();
                db.Add(new ProjectRevision(tenant, project, customer, company, checked(state.Revision + 1),
                    scope.ActorId, now, "value", content));
                await db.SaveChangesAsync(ct);
                return true;
            }, ct);
        }
        catch (CustomerException e) when (e.Error == CustomerError.Conflict)
        {
            var current = await ReadFile(tenant, customer, project, null, ct);
            if (current.Partial || current.Project.CompanyId != company ||
                !costs.All(cost => current.Values.Any(v => Recorded(v, cost)))) throw;
        }
    }

    private static bool Recorded(ProjectValue value, PurchasedCost cost)
    {
        var proof = value.Purchase;
        if (proof == null || proof.IncomingId != cost.Source.IncomingId || proof.Position != cost.Source.Position)
            return false;
        if (value.PackageId != cost.PackageId || value.Amount != ProjectAnalysis.Number(cost.Amount, true) ||
            proof.OrderId != cost.Source.OrderId || proof.InvoiceLine != cost.Source.InvoiceLine) throw Stale();
        return true;
    }
}
