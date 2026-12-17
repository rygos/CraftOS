using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;

namespace CraftOS.Projects;

public sealed partial class OrderRegister
{
    private static string Label(string? value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(char.IsControl)) throw BadPlan();
        return value.Trim();
    }

    private static WorkEvent Plan(WorkState state, CustomerScope scope, ProjectFileAccess rights,
        ProjectChange input, PlanReferences references, DateTime now)
    {
        ProjectMember Member(Guid id) => references.Staff.SingleOrDefault(x => x.Person.UserId == id)
            ?? throw Unknown();
        if (input.LeaderId is Guid lead) return new(Leader: Member(lead).Person);
        if (input.Order is { } part)
        {
            var order = references.Order ?? throw Unknown();
            return new(Order: new(order.Id, order.Number, order.Title, Member(part.ResponsibleId).Person));
        }
        if (input.Site is { } site)
        {
            var property = references.Site ?? throw Unknown();
            var allowed = site.Readers ?? [];
            if (allowed.Length > 250 || allowed.Distinct().Count() != allowed.Length) throw BadPlan();
            var assigned = new AssignedSite(property.PropertyId, property.PropertyNumber, property.PropertyName,
                property.PropertyRevision, allowed.Select(Member).ToArray());
            if (!assigned.Visible(scope)) throw Denied();
            return new(Site: assigned);
        }
        if (input.Package is { } work)
        {
            if (work.Start == default || work.End < work.Start) throw BadPlan();
            if (!state.Orders.ContainsKey(work.OrderId) || !state.Sites.ContainsKey(work.SiteId)) throw Unknown();
            if (work.Id is Guid id)
            {
                if (!state.Packages.TryGetValue(id, out var previous)) throw Unknown();
                if (work.Done && state.Tasks.Values.Any(t => t.PackageId == id && !t.Done)) throw Stale();
                // A re-plan must never transfer existing readings or service costs to another order or site.
                if (previous.OrderId != work.OrderId || previous.SiteId != work.SiteId) throw Stale();
                if (state.Inspections.First(id) != null && (!work.Done || previous.Title != work.Title?.Trim()
                    || previous.Trade != work.Trade?.Trim())) throw Stale();
            }
            return new(Package: new(work.Id ?? Guid.CreateVersion7(), Label(work.Title, 160), work.OrderId,
                work.SiteId, Label(work.Trade, 80), Member(work.ResponsibleId).Person, work.Start, work.End, work.Done));
        }
        if (input.Phase != null || input.Task != null || input.Delay != null || input.Deadline != null ||
            input.ReviewDeadline != null)
            return ScheduleChange(state, input, references.Staff, scope.ActorId, now);
        if (input.Calculation is { } plan)
            return FromCalculation(state, plan, references, scope.ActorId, now);
        if (input.Entry is { } entry) return Record(state, entry, rights, scope.ActorId, now);
        if (input.Approve is Guid approval)
        {
            if (!state.Values.TryGetValue(approval, out var value) || !CanSee(rights, value.Metric)) throw Unknown();
            if (value.RecordedBy == scope.ActorId) throw Denied();
            if (value.Stage != "actual" || value.ApprovedBy.HasValue) throw Stale();
            return new(Values: [value with { ApprovedBy = scope.ActorId, ApprovedAt = now }]);
        }
        if (input.Service is { } service)
        {
            if (!state.Packages.ContainsKey(service.PackageId)) throw Unknown();
            var supplier = references.Supplier ?? throw Unknown();
            var net = ProjectAnalysis.Number(service.AgreedNet, true);
            return new(Service: new(Guid.CreateVersion7(), service.PackageId, supplier.Id, supplier.Name,
                Label(service.Scope, 240), net, "requested", null, null, now));
        }
        if (input.Progress is { } progress) return ServiceProgress(state, progress, scope.ActorId, now);
        if (input.Close is not { } close) throw BadPlan();
        if (state.Leader == null || state.Packages.Count == 0 || state.Packages.Values.Any(p => !p.Done) ||
            state.Tasks.Values.Any(t => !t.Done) || state.Deadlines.Values.Any(d => d.Status == "pending") ||
            state.Orders.Keys.Except(state.Packages.Values.Select(p => p.OrderId!.Value)).Any() ||
            state.Services.Values.Any(s => s.Status is not ("completed" or "cancelled"))) throw Stale();
        var report = ProjectAnalysis.Calculate(state.Packages.Keys.ToArray(), state.Values.Values.ToArray(), true, true);
        if (report.Totals.Any(t => t.Difference == null || t.Pending > 0)) throw Stale();
        return new(Closure: new(state.Revision + 1, state.Revision, scope.ActorId, now, Label(close.Note, 500), report));
    }
}
