using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.Postgres;
using CraftOS.Sales.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Sales.Infrastructure;

public sealed class CalculationService(SalesDbContext db, ITenantGate gate, CostEngine engine) : ICalculations
{
    private static CostAccess Rights(ModuleActor a)
    {
        var read = a.Can("sales.costs.read") && a.Can("catalog.purchase.read");
        var calculate = read && a.Can("sales.costs.calculate");
        return new(read, calculate, read && a.Can("sales.costs.configure"), a.Can("sales.estimates.read"),
            calculate && a.Can("catalog.products.read") && a.Can("catalog.assemblies.read"));
    }

    private static PolicyView View(CostPolicy p) =>
        new(p.Revision, p.Currency, Amount(p.Wage), Amount(p.Rate), p.MinimumBps, p.Reason, p.ActorId, p.OccurredAt);

    private static string Amount(decimal value) => value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    private Task<CostPolicy?> Latest(Guid tenantId, CancellationToken ct) =>
        db.Set<CostPolicy>().AsNoTracking().Where(p => p.TenantId == tenantId)
            .OrderByDescending(p => p.Revision).FirstOrDefaultAsync(ct);

    public Task<CostWorkspace> Workspace(Guid tenantId, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "sales.config.read", a => Rights(a).Read || Rights(a).ReadEstimates, async a =>
        {
            var rights = Rights(a);
            var active = rights.Read ? await Latest(tenantId, ct) : null;
            return new CostWorkspace(rights, active is null ? null : View(active));
        }, ct);

    public Task<PolicyView> Configure(Guid tenantId, SetCostPolicy input, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "sales.config.edit", a => Rights(a).Configure, async a =>
        {
            if (input.Revision < 0 || input.MinimumBps is < 0 or >= 10000 ||
                input.Currency is not ("EUR" or "CHF" or "USD" or "GBP")) throw Invalid();
            var active = await Latest(tenantId, ct);
            if ((active?.Revision ?? 0) != input.Revision) throw Conflict();
            var next = new CostPolicy(tenantId, input.Revision + 1, input.Currency, CostMath.Positive(input.Wage),
                CostMath.Positive(input.Rate), input.MinimumBps, CostMath.Label(input.Reason, 240), a.UserId, DateTime.UtcNow);
            db.Add(next);
            await db.SaveChangesAsync(ct);
            return View(next);
        }, ct, IsolationLevel.Serializable);

    private IQueryable<Calculation> Ledger(Guid tenantId) =>
        db.Set<Calculation>().AsNoTracking().Where(c => c.TenantId == tenantId);

    private static CalculationView Restore(Calculation row) =>
        JsonSerializer.Deserialize<CalculationView>(row.Detail) ?? throw Unavailable();

    private async Task<CalculationView?> Prior(Guid tenant, Guid actor, Guid request, string digest, CancellationToken ct)
    {
        var existing = await Ledger(tenant).SingleOrDefaultAsync(c => c.ActorId == actor && c.RequestId == request, ct);
        if (existing is null) return null;
        return existing.Digest == digest ? Restore(existing) : throw Conflict();
    }

    private sealed record Inputs(ModuleActor Actor, PolicyView? Policy, CalculationView? Prior);

    public async Task<CalculationView> Run(Guid tenantId, RunCalculation input, CancellationToken ct)
    {
        bool Authorize(ModuleActor a) => Rights(a).Calculate && (input.Standard is null || Rights(a).ResolveStandard);
        var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
        var initial = await db.RunScoped(gate, tenantId, "sales.cost.read", Authorize, async actor =>
        {
            var prior = await Prior(tenantId, actor.UserId, input.RequestId, digest, ct);
            if (prior is not null) return new Inputs(actor, null, prior);
            var policy = await Latest(tenantId, ct) ?? throw Conflict();
            return new Inputs(actor, View(policy), null);
        }, ct);
        if (initial.Prior != null) return initial.Prior;
        var result = await engine.Evaluate(tenantId, initial.Actor.UserId, input, initial.Policy!, ct);

        return await db.RunScoped(gate, tenantId, "sales.cost.edit", a => Authorize(a) &&
            a.UserId == initial.Actor.UserId && a.MembershipId == initial.Actor.MembershipId, async actor =>
        {
            var prior = await Prior(tenantId, actor.UserId, input.RequestId, digest, ct);
            if (prior != null) return prior;
            if ((await Latest(tenantId, ct))?.Revision != result.Policy.Revision) throw Conflict();
            var title = CostMath.Label(input.Title, 160);
            var content = JsonSerializer.Serialize(result);
            if (content.Length > 1048576) throw Invalid();
            db.Add(new Calculation(tenantId, result.Id, actor.UserId, input.RequestId, digest, result.Policy.Revision,
                title, input.PriceDate, result.State, result.Rule, content, result.OccurredAt));
            if (result.State == "eligible")
            {
                var estimate = CostEngine.External(result);
                var document = JsonSerializer.Serialize(estimate);
                if (document.Length > 524288) throw Invalid();
                db.Add(new Estimate(tenantId, result.Id, title, input.PriceDate, result.Policy.Currency,
                    decimal.Parse(estimate.Net, System.Globalization.CultureInfo.InvariantCulture),
                    document, actor.UserId, result.OccurredAt));
            }
            await db.SaveChangesAsync(ct);
            return result;
        }, ct, IsolationLevel.Serializable);
    }

    public Task<CalculationView> Read(Guid tenantId, Guid id, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "sales.cost.read", a => Rights(a).Read, async _ =>
            Restore(await Ledger(tenantId).SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw Missing()), ct);

    public Task<CalculationPage> List(Guid tenantId, bool estimates, Guid? after, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, estimates ? "sales.estimate.read" : "sales.cost.read",
            a => estimates ? Rights(a).ReadEstimates : Rights(a).Read, async _ =>
        {
            var records = estimates
                ? await db.Set<Estimate>().AsNoTracking().Where(e => e.TenantId == tenantId &&
                    (after == null || e.Id.CompareTo(after.Value) < 0)).OrderByDescending(e => e.Id).Take(26)
                    .Select(e => new CalculationItem(e.Id, e.Title, e.PriceDate, "estimate", e.OccurredAt)).ToArrayAsync(ct)
                : await Ledger(tenantId).Where(c => after == null || c.Id.CompareTo(after.Value) < 0)
                    .OrderByDescending(c => c.Id).Take(26)
                    .Select(c => new CalculationItem(c.Id, c.Title, c.PriceDate, c.State, c.OccurredAt)).ToArrayAsync(ct);
            return new CalculationPage(records.Take(25).ToArray(), records.Length > 25 ? records[24].Id : null);
        }, ct);

    public Task<EstimateView> Estimate(Guid tenantId, Guid id, CancellationToken ct) =>
        db.RunScoped(gate, tenantId, "sales.estimate.read", a => Rights(a).ReadEstimates, async _ =>
        {
            var text = await db.Set<Estimate>().AsNoTracking().Where(e => e.TenantId == tenantId && e.Id == id)
                .Select(e => e.Content).SingleOrDefaultAsync(ct) ?? throw Missing();
            return JsonSerializer.Deserialize<EstimateView>(text) ?? throw Unavailable();
        }, ct);
}
