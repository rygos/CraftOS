using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Scheduling.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class MobileOrders
{
    public Task<MobileOrderPage> Read(Guid tenant, Guid company, Guid customer, Guid project, Guid? after,
        CancellationToken ct) =>
        gate.WithActor(tenant, actor =>
        {
            if (!source.IsSession || !Allowed(actor, company, false)) throw Forbidden();
            if (customer == Guid.Empty || project == Guid.Empty || after == Guid.Empty) throw Invalid();
            return source.WithProject(tenant, company, customer, project, false, (revision, tasks) =>
                Scope(tenant, company, false, async current =>
                {
                    var person = await staff.Own(tenant, company, ct);
                    if (person.MembershipId != current.MembershipId) throw Forbidden();
                    var released = tasks(current.UserId, current.MembershipId).ToDictionary(t => t.TaskId);
                    return await Page(current, company, person, customer, project, revision, released, after, ct);
                }, ct), ct);
        }, ct);

    private Task SetPersonalScope(MobileWorker person, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.mobile_branch', {person.BranchId.ToString()}, true),
                   set_config('craftos.mobile_employee', {person.EmployeeId.ToString()}, true),
                   set_config('craftos.mobile_staff_version', {person.Revision.ToString()}, true),
                   set_config('craftos.mobile_action', 'self', true)
            """, ct);

    private async Task<MobileOrderPage> Page(ModuleActor actor, Guid company, MobileWorker person,
        Guid customer, Guid project, long revision, Dictionary<Guid, ReleasedTask> tasks, Guid? after,
        CancellationToken ct)
    {
        await SetPersonalScope(person, ct);
        var all = Stream(actor.TenantId, company, person.BranchId, person.EmployeeId);
        var now = clock.GetUtcNow().UtcDateTime;
        // Select the head BEFORE filtering by project, revision, withdrawal or booking.
        // The composite FK pins the immutable allocation (including branch/team evidence at grant).
        var rows = from r in all
                   where !all.Any(later => later.AppointmentId == r.AppointmentId && later.Revision > r.Revision)
                      && r.UserId == actor.UserId && r.MembershipId == actor.MembershipId
                      && r.EmployeeRevision == person.Revision && !r.Withdrawn
                      && r.CustomerId == customer && r.ProjectId == project && r.ProjectRevision == revision
                      && (r.TeamId == null || r.TeamId == person.TeamId)
                   join b in Current(actor.TenantId, company)
                       on new { Id = r.AppointmentId, Revision = r.AllocationRevision } equals new { b.Id, b.Revision }
                   where !b.Cancelled && b.PrivateMemberId == null && b.EndUtc > now
                      && (r.TeamId != null || b.EmployeeId == person.EmployeeId)
                   select new { r.Id, r.Revision, r.AllocationRevision, r.TaskId, r.PackageId, r.OrderId, r.SiteId,
                       r.TeamId, b.StartUtc, b.EndUtc };

        const int limit = 25;
        var items = new List<MobileOrderItem>(limit + 1);
        Guid? scanned = null;
        var cursorVisible = !after.HasValue;
        while (items.Count <= limit)
        {
            var batch = rows;
            if (scanned.HasValue) batch = batch.Where(r => r.Id.CompareTo(scanned.Value) > 0);
            else if (after.HasValue) batch = batch.Where(r => r.Id.CompareTo(after.Value) >= 0);
            var candidates = await batch.OrderBy(r => r.Id).Take(limit + 1).ToArrayAsync(ct);
            if (candidates.Length == 0) break;
            var blocks = await availability.Unavailable(actor.TenantId, company, [person.EmployeeId],
                candidates.Min(b => b.StartUtc), candidates.Max(b => b.EndUtc), ct);
            foreach (var row in candidates)
            {
                var start = row.StartUtc < now ? now : row.StartUtc;
                if (!tasks.TryGetValue(row.TaskId, out var task) ||
                    !Matches(task, row.TaskId, row.PackageId, row.OrderId, row.SiteId, row.TeamId) ||
                    blocks.Any(b => b.StartUtc < row.EndUtc && b.EndUtc > start)) continue;
                if (row.Id == after) cursorVisible = true;
                else items.Add(new(row.Id, row.Revision, row.AllocationRevision, row.TaskId,
                    row.PackageId, row.OrderId, task.OrderNumber, row.SiteId));
            }
            if (!cursorVisible || candidates.Length <= limit) break;
            scanned = candidates[^1].Id;
        }
        if (!cursorVisible) throw Missing();
        return new(items.Count == 0 ? null : revision, items.Take(limit).ToArray(),
            items.Count > limit ? items[limit - 1].AssignmentId : null);
    }
}
