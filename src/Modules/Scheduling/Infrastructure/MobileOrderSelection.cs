using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Scheduling.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class MobileOrders
{
    private sealed record Pointer(Guid Id, MobileTaskKey Key);

    public Task<MobileOrderList> List(Guid tenant, Guid company, Guid? after, CancellationToken ct) =>
        gate.WithActor(tenant, async actor =>
        {
            if (!source.IsSession || !Allowed(actor, company, false)) throw Forbidden();
            if (after == Guid.Empty) throw Invalid();

            // Only pointers survive a round. No preliminary result can leave this request.
            const int width = 27;
            Pointer[] kept = [];
            Guid? scanned = null;
            while (true)
            {
                var batch = await Discover(tenant, company, after, scanned, null, width, ct);
                var done = batch.Length < width;
                if (batch.Length == 0 && kept.Length == 0)
                {
                    if (after.HasValue) throw Missing();
                    return new MobileOrderList([], null);
                }
                if (batch.Length != 0) scanned = batch[^1].Id;

                // Avoid rereading the retained hits for each one or two hidden candidates.
                // The first batch always checked the cursor. Recheck it again with all final hits.
                if (kept.Length + batch.Length > width)
                {
                    var probe = await Resolve(tenant, company, batch, (index, rows) => Task.FromResult(index.List(rows)), ct);
                    var ids = probe.Items.Select(item => item.AssignmentId).ToHashSet();
                    batch = batch.Where(p => ids.Contains(p.Id)).Take(width - kept.Length).ToArray();
                    if (probe.Next.HasValue || batch.Length < ids.Count)
                    {
                        // Revisit the unconsumed suffix if a provisional hit was revoked.
                        scanned = batch[^1].Id;
                        done = false;
                    }
                    if (!done && kept.Length + batch.Length < (after.HasValue ? 27 : 26))
                    {
                        kept = [.. kept, .. batch];
                        continue;
                    }
                }
                Pointer[] pending = [.. kept, .. batch];
                var page = await Resolve(tenant, company, pending, (index, rows) => Task.FromResult(index.List(rows, after)), ct);
                if (page.Next.HasValue || done) return page;

                var visible = page.Items.Select(item => item.AssignmentId).ToHashSet();
                kept = pending.Where(p => p.Id == after || visible.Contains(p.Id)).ToArray();
            }
        }, ct);

    public Task<MobileOrderDetail> Detail(Guid tenant, Guid company, Guid assignmentId, CancellationToken ct) =>
        WithExactOwnAssignment(tenant, company, assignmentId,
            (capture, _) => Task.FromResult(OrderIndex.PublicDetail(capture)), ct);

    public Task<MobileOrderLabelsDetail> Labels(Guid tenant, Guid company, Guid assignmentId, CancellationToken ct) =>
        WithExactOwnAssignment(tenant, company, assignmentId,
            (capture, release, _) => Task.FromResult(OrderIndex.PublicLabels(capture, release?.Labels)), true, ct);

    public Task<MobileOrderVisitDetail> Visit(Guid tenant, Guid company, Guid assignmentId, CancellationToken ct) =>
        WithExactOwnAssignment(tenant, company, assignmentId,
            (capture, release, _) => Task.FromResult(OrderIndex.PublicVisit(capture, release?.Labels)), true, ct);

    Task<T> IMobileOrderCapture.WithExactOwnAssignment<T>(Guid tenant, Guid company, Guid assignmentId,
        Func<OwnMobileOrderCapture, CancellationToken, Task<T>> read, CancellationToken ct) =>
        WithExactOwnAssignment(tenant, company, assignmentId, read, ct);

    private Task<T> WithExactOwnAssignment<T>(Guid tenant, Guid company, Guid assignmentId,
        Func<OwnMobileOrderCapture, CancellationToken, Task<T>> read, CancellationToken ct) =>
        WithExactOwnAssignment(tenant, company, assignmentId, (capture, _, token) => read(capture, token), false, ct);

    private Task<T> WithExactOwnAssignment<T>(Guid tenant, Guid company, Guid assignmentId,
        Func<OwnMobileOrderCapture, MobileTaskRelease?, CancellationToken, Task<T>> read, bool labels, CancellationToken ct) =>
        gate.WithActor(tenant, async actor =>
        {
            if (!source.IsSession || !Allowed(actor, company, false)) throw Forbidden();
            if (assignmentId == Guid.Empty) throw Invalid();
            var keys = await Discover(tenant, company, null, null, assignmentId, 1, ct);
            if (keys.Length != 1) throw Missing();
            return await Resolve(tenant, company, keys, (index, rows) =>
            {
                var row = rows.SingleOrDefault();
                return index.WithCapture(assignmentId, row, (capture, token) => read(capture, row?.Release, token),
                    source.CheckSession, clock, ct);
            }, ct, labels);
        }, ct);

    private async Task<MobileWorker> PersonalScope(ModuleActor actor, Guid company, CancellationToken ct)
    {
        var person = await staff.Own(actor.TenantId, company, ct);
        if (person.MembershipId != actor.MembershipId) throw Forbidden();
        await SetPersonalScope(person, ct);
        return person;
    }

    // End this short read before acquiring any CRM or project locks. No candidates are returned to the caller.
    private Task<Pointer[]> Discover(Guid tenant, Guid company, Guid? after, Guid? scanned, Guid? detail,
        int take, CancellationToken ct) =>
        Scope(tenant, company, false, async actor =>
        {
            var person = await PersonalScope(actor, company, ct);
            var all = Stream(tenant, company, person.BranchId, person.EmployeeId);
            var now = clock.GetUtcNow().UtcDateTime;
            var heads = from r in all
                        where !r.Withdrawn && !all.Any(later =>
                            later.AppointmentId == r.AppointmentId && later.Revision > r.Revision)
                        join b in Current(tenant, company)
                            on new { Id = r.AppointmentId, Revision = r.AllocationRevision }
                            equals new { b.Id, b.Revision }
                        where !b.Cancelled && b.PrivateMemberId == null && b.EndUtc > now
                        select r;
            if (detail.HasValue) heads = heads.Where(r => r.Id == detail.Value);
            else if (scanned.HasValue) heads = heads.Where(r => r.Id.CompareTo(scanned.Value) > 0);
            else if (after.HasValue) heads = heads.Where(r => r.Id.CompareTo(after.Value) >= 0);
            return await heads.OrderBy(r => r.Id).Take(take)
                .Select(r => new Pointer(r.Id, new MobileTaskKey(r.CustomerId, r.ProjectId, r.TaskId, r.SiteId)))
                .ToArrayAsync(ct);
        }, ct);

    // The CRM and Projects transactions keep their shared locks through this final personal read.
    private Task<T> Resolve<T>(Guid tenant, Guid company, Pointer[] pending,
        Func<OrderIndex, IndexCandidate[], Task<T>> project, CancellationToken ct, bool labels = false)
    {
        Task<T> Read(MobileTaskRelease[] releases) =>
            Scope(tenant, company, false, async actor =>
            {
                var person = await PersonalScope(actor, company, ct);
                var ids = pending.Select(p => p.Id).ToArray();
                var all = Stream(tenant, company, person.BranchId, person.EmployeeId);
                var rows = await (from r in all
                                  where ids.Contains(r.Id)
                                  join b in Current(tenant, company)
                                      on new { Id = r.AppointmentId, Revision = r.AllocationRevision }
                                      equals new { b.Id, b.Revision }
                                  join a in db.Set<Allocation>().AsNoTracking()
                                      on new { b.TenantId, b.CompanyId, AppointmentId = b.Id, b.Revision }
                                      equals new { a.TenantId, a.CompanyId, a.AppointmentId, a.Revision }
                                  orderby r.Id
                                  select new
                                  {
                                      Grant = new IndexGrant(r.TenantId, r.CompanyId, r.BranchId, r.EmployeeId,
                                          r.EmployeeRevision, r.MembershipId, r.AppointmentId, r.Id, r.Revision,
                                          all.Where(n => n.AppointmentId == r.AppointmentId).Max(n => n.Revision),
                                          r.Withdrawn, new MobileOrderLink(r.AllocationRevision, r.TeamId, r.UserId,
                                              r.CustomerId, r.ProjectId, r.ProjectRevision, r.TaskId, r.PackageId,
                                              r.OrderId, r.SiteId)),
                                      Current = b, Booking = a
                                  }).ToArrayAsync(ct);
                PlanningBlock[] blocks = rows.Length == 0 ? [] : await availability.Unavailable(tenant, company,
                    [person.EmployeeId], rows.Min(r => r.Current.StartUtc), rows.Max(r => r.Current.EndUtc), ct);
                await source.CheckSession(ct);
                var index = new OrderIndex(tenant, company, actor, source.IsSession, person, clock.GetUtcNow());
                var tasks = releases.ToDictionary(r => new MobileTaskKey(r.Customer, r.Project, r.Task.TaskId, r.Task.SiteId));
                return await project(index, rows.Select(r =>
                {
                    var link = r.Grant.Link;
                    var key = new MobileTaskKey(link.CustomerId, link.ProjectId, link.TaskId, link.SiteId);
                    return new IndexCandidate(r.Grant, r.Current, r.Booking, tasks.GetValueOrDefault(key), blocks);
                }).ToArray());
            }, ct);

        if (labels)
        {
            if (pending.Length != 1) throw Invalid();
            return source.WithLabelSelection(tenant, company, pending[0].Key, Read, ct);
        }
        return source.WithSelection(tenant, company, pending.Select(p => p.Key).Distinct().ToArray(), Read, ct);
    }
}
