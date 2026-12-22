using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using CraftOS.Sales.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

public sealed partial class OrderRegister : IProjectWork
{
    private static CustomerException Denied() => new(CustomerError.Forbidden);
    private static CustomerException Unknown() => new(CustomerError.NotFound);
    private static CustomerException Stale() => new(CustomerError.Conflict);
    private static CustomerException BadPlan() => new(CustomerError.Invalid);

    private Task<T> InFile<T>(Guid tenant, Guid customer, Guid project, string? operation,
        Func<CustomerScope, ProjectRecord, Task<T>> action, CancellationToken ct) =>
        customers.WithCustomer(tenant, customer, operation != null, scope =>
        {
            if (!scope.Rights.Activity.ReadProjects) throw Denied();
            return Transaction(scope, operation == null ? "directory" : "register", async () =>
            {
                if (operation != null)
                {
                    // A time allocation checks the project under the matching shared lock.
                    var key = $"{tenant:N}/{project:N}";
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.project_plan'), hashtext({key}))", ct);
                }
                var record = await Projects(scope, customer).SingleOrDefaultAsync(p => p.Id == project, ct)
                    ?? throw Unknown();
                return await action(scope, Entry(record));
            }, ct, projectChange: operation);
        }, ct);

    private async Task<WorkState> LoadFile(Guid tenant, ProjectRecord project, CancellationToken ct)
    {
        var state = new WorkState();
        var rows = db.Set<ProjectRevision>().AsNoTracking().Where(r => r.TenantId == tenant &&
            r.ProjectId == project.Id && r.CustomerId == project.CustomerId && r.CompanyId == project.CompanyId)
            .OrderBy(r => r.Revision);
        await foreach (var row in rows.AsAsyncEnumerable().WithCancellation(ct)) state.Apply(row);
        return state;
    }

    private static ProjectFileAccess Rights(CustomerScope scope, bool partial, bool closed)
    {
        var a = scope.Rights.Activity;
        var writable = !partial && !closed;
        return new(writable && a.EditProjects, a.ReadOrders, scope.Rights.Properties.Read,
            a.ReadProjectTime, a.ReadProjectCosts, writable && a.MaintainProjectValues,
            writable && a.AuthorizeProjectValues, writable && a.ManageContractors && a.ReadProjectCosts,
            writable && a.CloseProjects && a.ReadProjectTime && a.ReadProjectCosts,
            writable && a.ManageDeadlines, writable && a.ReviewDeadlines);
    }

    private ProjectFile DisplayFile(CustomerScope scope, ProjectRecord project, WorkState state, Guid? siteId)
    {
        var sites = state.Sites.Values.Where(s => s.Visible(scope)).ToArray();
        if (siteId != null && !sites.Any(s => s.Id == siteId)) throw Unknown();
        var partial = sites.Length != state.Sites.Count;
        var rights = Rights(scope, partial, state.Closure != null);
        var selected = sites.Where(s => siteId == null || siteId == s.Id).Select(s => s.Id).ToHashSet();
        var packages = state.Packages.Values.Where(p => selected.Contains(p.SiteId)).OrderBy(p => p.Start)
            .ThenBy(p => p.Id).ToArray();
        var keys = packages.Select(p => p.Id).ToHashSet();
        var values = state.Values.Values.Where(v => keys.Contains(v.PackageId) && CanSee(rights, v.Metric)).ToArray();
        var orders = rights.Orders ? state.Orders.Values.Where(o =>
            !partial && siteId == null || packages.Any(p => p.OrderId == o.Id)).ToArray() : [];
        var analysis = ProjectAnalysis.Calculate(keys.ToArray(), values, rights.Time, rights.Costs);
        var report = rights.Time && rights.Costs && !partial && siteId == null ? state.Closure : null;
        return new(project, state.Revision, state.Leader, orders,
            sites.Select(s => new ProjectSite(s.Id, s.Number, s.Name, s.PropertyRevision, s.Readers.Length != 0,
                rights.Edit ? s.Readers.Select(r => r.Person.UserId).ToArray() : null)).ToArray(),
            rights.Orders ? packages : packages.Select(p => p with { OrderId = null }).ToArray(),
            values, rights.Costs ? state.Services.Values.Where(s => keys.Contains(s.PackageId)).ToArray() : [],
            analysis, state.Closure != null, report, rights, siteId, partial,
            ScheduleView(state, keys, partial || siteId != null),
            state.Inspections.View(scope, keys, partial || siteId != null, InspectionDay(ContractNow())));
    }

    private static bool CanSee(ProjectFileAccess rights, string? metric) => metric switch
    {
        "time" => rights.Time,
        "cost" => rights.Costs,
        "material" => true,
        _ => false
    };

    public Task<ProjectFile> ReadFile(Guid tenantId, Guid customerId, Guid projectId, Guid? siteId, CancellationToken ct) =>
        InFile(tenantId, customerId, projectId, null, async (scope, project) =>
            DisplayFile(scope, project, await LoadFile(tenantId, project, ct), siteId), ct);

    public async Task<ProjectPerson[]> People(Guid tenantId, Guid customerId, Guid projectId, CancellationToken ct)
    {
        var file = await ReadFile(tenantId, customerId, projectId, null, ct);
        if (!file.Rights.Edit && file.Inspections?.Rights.Defects != true) throw Denied();
        return (await sources.Team(tenantId, file.Project.CompanyId, ct)).Select(m => m.Person).ToArray();
    }

    public async Task<AssignableOrders> Options(Guid tenantId, Guid customerId, Guid projectId, Guid? after,
        CancellationToken ct)
    {
        var file = await ReadFile(tenantId, customerId, projectId, null, ct);
        if (!file.Rights.Edit || !file.Rights.Orders) throw Denied();
        return await InScope<AssignableOrders>(tenantId, customerId, false, async (scope, orders) =>
        {
            if (!scope.Rights.Activity.EditProjects) throw Denied();
            var query = orders.Where(o => o.CompanyId == file.Project.CompanyId);
            if (after is Guid cursor) query = query.Where(o => o.Id.CompareTo(cursor) < 0);
            var result = await query.OrderByDescending(o => o.Id).Take(26).ToArrayAsync(ct);
            return new(result.Take(25).Select(View).ToArray(), result.Length > 25 ? result[24].Id : null);
        }, ct);
    }

    private static string Operation(ProjectChange input)
    {
        var choices = new (string Kind, object? Input)[] { ("leader", input.LeaderId), ("order", input.Order),
            ("site", input.Site), ("package", input.Package), ("calculation", input.Calculation), ("value", input.Entry),
            ("approval", input.Approve), ("service", input.Service), ("progress", input.Progress), ("close", input.Close),
            ("phase", input.Phase), ("task", input.Task), ("delay", input.Delay), ("deadline", input.Deadline),
            ("deadline_review", input.ReviewDeadline) };
        var selected = choices.Where(i => i.Input != null).ToArray();
        if (input.Revision < 0 || selected.Length != 1) throw BadPlan();
        return selected[0].Kind;
    }

    private static void Authorize(ProjectFileAccess rights, string kind)
    {
        var allowed = kind switch
        {
            "leader" or "phase" or "task" or "delay" => rights.Edit,
            "deadline" => rights.Deadlines,
            "deadline_review" => rights.ReviewDeadlines,
            "order" => rights.Edit && rights.Orders,
            "site" => rights.Edit && rights.Properties,
            "package" => rights.Edit && rights.Properties && rights.Orders,
            "calculation" => rights.Values && rights.Time && rights.Costs,
            "value" => rights.Values,
            "approval" => rights.Approve,
            "service" or "progress" => rights.Services,
            "close" => rights.Close,
            _ => false
        };
        if (!allowed) throw Denied();
    }

    // Resolve other modules outside the Projects transaction. The target and permissions are checked again on append.
    private sealed record PlanReferences(ProjectMember[] Staff, OrderEntry? Order, PropertyReference? Site,
        CustomerSummary? Supplier, CalculationView? Calculation);

    private async Task<PlanReferences> ResolvePlan(Guid tenant, ProjectRecord project, string kind,
        ProjectChange input, CancellationToken ct)
    {
        var staff = kind is "leader" or "order" or "package" or "task" || input.Site?.Readers is { Length: > 0 }
            ? await sources.Team(tenant, project.CompanyId, ct) : [];
        var order = input.Order == null ? null : await Read(tenant, project.CustomerId, input.Order.OrderId, ct);
        if (order != null && order.CompanyId != project.CompanyId) throw Unknown();
        var site = input.Site == null ? null :
            await properties.Resolve(tenant, project.CustomerId, input.Site.PropertyId, ct);
        if (site != null && (site.TenantId != tenant || site.CustomerId != project.CustomerId)) throw Unknown();
        var supplier = input.Service == null ? null : (await clients.Read(tenant, input.Service.SupplierId, ct)).Customer;
        if (supplier != null && (supplier.Id == project.CustomerId || supplier.Archived || supplier.Kind != "business"))
            throw Unknown();
        var calculation = input.Calculation == null ? null :
            await calculations.Read(tenant, input.Calculation.CalculationId, ct);
        return new(staff, order, site, supplier, calculation);
    }

    public async Task<ProjectFile> Apply(Guid tenantId, Guid customerId, Guid projectId, ProjectChange input,
        CancellationToken ct)
    {
        var kind = Operation(input);
        var project = await InFile(tenantId, customerId, projectId, null, (scope, record) =>
        {
            Authorize(Rights(scope, false, false), kind);
            return Task.FromResult(record);
        }, ct);
        var references = await ResolvePlan(tenantId, project, kind, input, ct);
        try
        {
            return await InFile(tenantId, customerId, projectId, kind, async (scope, target) =>
            {
                var state = await LoadFile(tenantId, target, ct);
                var partial = state.Sites.Values.Any(s => !s.Visible(scope));
                var rights = Rights(scope, partial, false);
                Authorize(rights, kind);
                if (state.Closure != null)
                {
                    if (kind == "close") return DisplayFile(scope, target, state, null);
                    throw Stale();
                }
                if (input.Revision != state.Revision) throw Stale();
                var now = clock.GetUtcNow().UtcDateTime;
                var change = Plan(state, scope, rights, input, references, now);
                var content = JsonSerializer.Serialize(change);
                if (content.Length > 8388608) throw BadPlan();
                var row = new ProjectRevision(tenantId, projectId, customerId, target.CompanyId,
                    checked(state.Revision + 1), scope.ActorId, now, kind, content);
                db.Add(row);
                await db.SaveChangesAsync(ct);
                state.Apply(row);
                return DisplayFile(scope, target, state, null);
            }, ct);
        }
        catch (CustomerException e) when (kind == "close" && e.Error == CustomerError.Conflict)
        {
            var current = await ReadFile(tenantId, customerId, projectId, null, ct);
            if (current.Closure == null) throw;
            return current;
        }
    }
}
