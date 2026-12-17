using System.Text.Json.Serialization;

namespace CraftOS.Sales.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetCostPolicy(long Revision, string? Currency, string? Wage, string? Rate,
    [property: JsonRequired] int MinimumBps, string? Reason);

public sealed record PolicyView(long Revision, string Currency, string Wage, string Rate, int MinimumBps,
    string Reason, Guid ActorId, DateTime OccurredAt);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PriceBand(string? From, string? Amount);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CostItem(string? Kind, string? Name, string? Unit, string? Quantity,
    string? PriceUnit, string? Amount, string? Rate, PriceBand[]? Bands);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CostTerms(int OverheadBps, int RiskBps, int ProfitBps, int DiscountBps);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StandardWork(Guid AssemblyId, Guid EditionId, string? Quantity, string? Rate);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RunCalculation(Guid RequestId, long PolicyRevision, DateOnly PriceDate, string? Title,
    CostTerms? Terms, CostItem[]? Items, StandardWork? Standard);

public sealed record CostAccess(bool Read, bool Calculate, bool Configure, bool ReadEstimates, bool ResolveStandard);
public sealed record CostWorkspace(CostAccess Rights, PolicyView? Policy);
public sealed record CostIssue(int Position, string Code, string Name);
public sealed record SourcePrice(Guid Id, Guid VariantId, string? Supplier, long Revision, DateOnly ValidFrom);
public sealed record CalculatedItem(string Kind, string Name, string Unit, string Quantity, string PriceUnit,
    string Amount, string? Threshold, string? Rate, string Cost, string Basis, string Net, SourcePrice? Source);
public sealed record CostSummary(string Material, string Labor, string Travel, string Subcontract, string FixedOverhead,
    string Overhead, string Costs, string Basis, string Risk, string Profit, string BeforeDiscount, string Discount,
    string Net, string Contribution, string MarginPercent);
public sealed record CalculationView(Guid Id, Guid ActorId, DateTime OccurredAt, string Rule, string State,
    PolicyView Policy, RunCalculation Input, CalculatedItem[] Lines, CostSummary? Totals, CostIssue[] Issues,
    string? StandardReference);
public sealed record EstimateLine(string Name, string Unit, string Quantity, string Net);
public sealed record EstimateView(Guid Id, string Title, string Notice, DateOnly PriceDate,
    string Currency, string Net, EstimateLine[] Items, string[] Assumptions);
public sealed record CalculationItem(Guid Id, string Title, DateOnly PriceDate, string State, DateTime OccurredAt);
public sealed record CalculationPage(CalculationItem[] Items, Guid? Next);

public interface ICalculations
{
    Task<CostWorkspace> Workspace(Guid tenantId, CancellationToken ct);
    Task<PolicyView> Configure(Guid tenantId, SetCostPolicy input, CancellationToken ct);
    Task<CalculationView> Run(Guid tenantId, RunCalculation input, CancellationToken ct);
    Task<CalculationView> Read(Guid tenantId, Guid id, CancellationToken ct);
    Task<CalculationPage> List(Guid tenantId, bool estimates, Guid? after, CancellationToken ct);
    Task<EstimateView> Estimate(Guid tenantId, Guid id, CancellationToken ct);
}
