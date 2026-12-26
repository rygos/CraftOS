using System.Text.Json.Serialization;

namespace CraftOS.Projects.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProjectChange([property: JsonRequired] long Revision, Guid? LeaderId, SubOrderPlan? Order,
    SitePlan? Site, SchedulePlan? Package, CalculationPlan? Calculation, ProjectEntry? Entry, Guid? Approve,
    ServicePlan? Service, ServiceChange? Progress, Completion? Close,
    PhaseInput? Phase, TaskInput? Task, DelayInput? Delay, DeadlineInput? Deadline, DeadlineDecision? ReviewDeadline);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SubOrderPlan(Guid OrderId, Guid ResponsibleId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SitePlan(Guid PropertyId, Guid[]? Readers);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SchedulePlan(Guid? Id, string? Title, Guid OrderId, Guid SiteId, string? Trade,
    Guid ResponsibleId, DateOnly Start, DateOnly End, [property: JsonRequired] bool Done);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CalculationPlan(Guid PackageId, Guid CalculationId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProjectEntry(Guid? Id, Guid PackageId, string? Stage, string? Metric, string? Material,
    string? Unit, string? Amount, string? Source, string? Correction);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ServicePlan(Guid PackageId, Guid SupplierId, string? Scope, string? AgreedNet);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ServiceChange(Guid ServiceId, string? Status, string? Reference, string? InvoiceNet);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Completion(string? Note);

public sealed record ProjectOrder(Guid Id, string Number, string Title, ProjectPerson Responsible);
public sealed record ProjectSite(Guid Id, string Number, string Name, long PropertyRevision,
    bool Restricted, Guid[]? Readers);
public sealed record ProjectPackage(Guid Id, string Title, Guid? OrderId, Guid SiteId, string Trade,
    ProjectPerson Responsible, DateOnly Start, DateOnly End, bool Done);
public sealed record PurchaseSource(Guid IncomingId, string Invoice, string InvoiceLine, string PurchaseNumber,
    int Position, Guid OrderId, string OrderNumber, string[] DeliveryNotes);
public sealed record PurchasedCost(Guid PackageId, string Amount, PurchaseSource Source, Guid? PlanId,
    string? Material, string? Unit, string? Quantity, string? PlanSource);
public sealed record ProjectValue(Guid Id, Guid PackageId, string Stage, string Metric, string? Material,
    string Unit, string Amount, string Source, Guid? CalculationId, Guid? ServiceId,
    Guid RecordedBy, DateTime RecordedAt, Guid? ApprovedBy, DateTime? ApprovedAt, string? Correction,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PurchaseSource? Purchase = null);
public sealed record ProjectService(Guid Id, Guid PackageId, Guid SupplierId, string Supplier, string Scope,
    string AgreedNet, string Status, string? Award, string? Invoice, DateTime ChangedAt);
public sealed record ProjectMeasure(string Metric, string? Material, string Unit, string? Planned, string? Actual,
    string? Difference, int Pending, Guid[] Sources);
public sealed record PackageResult(Guid PackageId, ProjectMeasure[] Measures);
public sealed record ProjectResult(ProjectMeasure[] Totals, PackageResult[] Packages);
public sealed record ProjectClosure(long Revision, long DataRevision, Guid ActorId, DateTime OccurredAt,
    string Note, ProjectResult Report);
public sealed record ProjectFileAccess(bool Edit, bool Orders, bool Properties, bool Time, bool Costs, bool Values,
    bool Approve, bool Services, bool Close, bool Deadlines, bool ReviewDeadlines);
public sealed record ProjectFile(ProjectRecord Project, long Revision, ProjectPerson? Leader, ProjectOrder[] Orders,
    ProjectSite[] Sites, ProjectPackage[] Packages, ProjectValue[] Values, ProjectService[] Services,
    ProjectResult Analysis, bool Closed, ProjectClosure? Closure, ProjectFileAccess Rights, Guid? SiteId, bool Partial,
    ProjectSchedule Schedule, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    InspectionLog? Inspections = null);
public sealed record AssignableOrders(OrderEntry[] Items, Guid? Next);

public sealed record RegisterItem(Guid Id, Guid CompanyId, Guid CustomerId, string Number, string Name,
    DateTime CreatedAt, bool Completed, bool FromQuote, bool CanInspect, string Customer, bool Archived,
    bool CanReadContract = false);
public sealed record ProjectIndex(RegisterItem[] Items, Guid? Next, ProjectCompany[] Companies, bool Projects,
    bool Orders, bool Edit, bool EditOrders, bool ManageNumbers, bool Share, bool ListingOrders,
    bool ManageProjectNumbers = false);

public interface IProjectWork
{
    Task RecordCosts(Guid tenant, Guid company, Guid customer, Guid project, PurchasedCost[] costs, CancellationToken ct);
    Task<ProjectIndex> Browse(Guid tenantId, bool orders, Guid? companyId, string? term, Guid? after,
        CancellationToken ct);
    Task<ProjectFile> ReadFile(Guid tenantId, Guid customerId, Guid projectId, Guid? siteId, CancellationToken ct);
    Task<ProjectFile> Apply(Guid tenantId, Guid customerId, Guid projectId, ProjectChange input, CancellationToken ct);
    Task<ProjectPerson[]> People(Guid tenantId, Guid customerId, Guid projectId, CancellationToken ct);
    Task<AssignableOrders> Options(Guid tenantId, Guid customerId, Guid projectId, Guid? after, CancellationToken ct);
}
