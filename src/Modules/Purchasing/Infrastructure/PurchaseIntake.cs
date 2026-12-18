using System.Text.Json;
using CraftOS.Context;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.PurchaseRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice
{
    public async Task<AvailableProjects> Projects(Guid tenant, Guid company, string? term, Guid? after, CancellationToken ct)
    {
        await Scope(tenant, company, "project", _ => Task.FromResult(true), ct);
        return await sources.Browse(tenant, company, term, after, ct);
    }

    public async Task<MaterialPlan> Plan(Guid tenant, Guid company, Guid customerId, Guid projectId, CancellationToken ct)
    {
        await Scope(tenant, company, "plan", _ => Task.FromResult(true), ct);
        var plan = await sources.Plan(tenant, company, customerId, projectId, ct);
        return await Scope(tenant, company, "prepare", async actor =>
        {
            if (!Rights(actor).Plans) throw Forbidden();
            var ids = plan.Items.Select(p => p.Id).ToArray();
            var allocated = await Rows<PurchaseDemand>(tenant, company)
                .Where(d => d.PlanId.HasValue && ids.Contains(d.PlanId.Value))
                .Select(d => d.PlanId).ToHashSetAsync(ct);
            return plan with { Items = plan.Items.Select(p => p with { Allocated = allocated.Contains(p.Id) }).ToArray() };
        }, ct);
    }

    private async Task<DemandReceipt?> Receipt(Guid tenant, Guid company, AddDemand input, CancellationToken ct)
    {
        var planId = input.Project?.PlanId;
        var matches = await Rows<PurchaseDemand>(tenant, company)
            .Where(d => d.RequestId == input.RequestId || (planId != null && d.PlanId == planId)).ToArrayAsync(ct);
        if (matches.Length == 0) return null;
        var line = Decode<DemandLine>(matches[0].Content);
        if (matches.Length != 1 || !Matches(line, input)) throw Conflict();
        var origin = await Rows<PurchaseOrigin>(tenant, company).SingleOrDefaultAsync(o => o.DemandId == line.Id, ct);
        return new(line, origin?.OrderId);
    }

    private void CheckSource(ModuleActor actor, AddDemand request)
    {
        var rights = Rights(actor);
        if (request.Project != null && (!rights.Projects || request.ReleasePlan && !rights.Plans)) throw Forbidden();
    }

    public async Task<DemandReceipt> Add(Guid tenant, Guid company, AddDemand input, CancellationToken ct)
    {
        var request = Normalize(input);
        var existing = await Scope(tenant, company, "prepare", actor =>
        {
            CheckSource(actor, request);
            return Receipt(tenant, company, request, ct);
        }, ct);
        if (existing != null) return existing;
        var supplier = await Scope(tenant, company, "prepare",
            _ => SupplierAt(tenant, request.SupplierId, false, ct), ct);
        var product = await articles.Find(tenant, supplier.Number, request.SupplierItem!, ct);
        var article = Article(product, request.VariantId);
        MaterialPlan? plan = null;
        PlanMaterial? material = null;
        if (request.Project is { } project)
        {
            plan = await sources.Plan(tenant, company, project.CustomerId, project.ProjectId, ct);
            if (project.PlanId is Guid planId)
            {
                if (project.ProjectRevision != plan.Revision) throw Conflict();
                material = plan.Items.SingleOrDefault(p => p.Id == planId) ?? throw Missing();
            }
        }
        var quantity = Quantity(material?.Quantity ?? request.Quantity);
        LineNet(quantity, request.UnitNet!, null);
        return await Scope(tenant, company, "demand", async actor =>
        {
            CheckSource(actor, request);
            var prior = await Receipt(tenant, company, request, ct);
            if (prior != null) return prior;
            var current = await SupplierAt(tenant, request.SupplierId, true, ct);
            if (supplier != current) throw Conflict();
            var line = new DemandLine(Guid.CreateVersion7(), request.RequestId, current.Id, current.Number, current.Name,
                article, quantity, material?.Unit ?? request.Unit!, request.UnitNet!, request.NeededBy,
                request.Warehouse, plan?.Project, material, request.Project?.ProjectRevision, actor.UserId, Now);
            db.Add(new PurchaseDemand(tenant, company, line.Id, line.RequestId, current.Id, material?.Id,
                JsonSerializer.Serialize(line), actor.UserId, line.RecordedAt));
            await db.SaveChangesAsync(ct);
            return new DemandReceipt(line, null);
        }, ct);
    }
}
