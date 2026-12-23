using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Scheduling.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Scheduling;

public sealed partial class MobileOrders
{
    // Request-local, pure projection. All evidence comes from the protected server-side reads.
    // LatestRevision is the head of the full personal booking stream BEFORE project or cursor filtering.
    internal sealed record IndexGrant(Guid Tenant, Guid Company, Guid Branch, Guid Employee, long EmployeeRevision,
        Guid Membership, Guid Appointment, Guid Id, long Revision, long LatestRevision, bool Withdrawn,
        MobileOrderLink Link);

    // Only a currently open task from WithReleasedTasks for this exact user and membership qualifies.
    internal sealed record IndexTask(Guid Tenant, Guid Company, Guid User, Guid Membership, Guid Customer,
        Guid Project, long Revision, ReleasedTask Task);

    internal sealed record IndexCandidate(IndexGrant Grant, Appointment Current, Allocation Booking,
        IndexTask? Release, PlanningBlock[] Absences);

    internal sealed record IndexItem(Guid AssignmentId, long AssignmentRevision, string OrderNumber);
    internal sealed record IndexPage(IndexItem[] Items, Guid? Next);
    internal sealed record IndexDetail(long ProjectRevision, MobileOrderItem Assignment);

    internal sealed class OrderIndex
    {
        private readonly ModuleActor actor;
        private readonly Guid company;
        private readonly MobileWorker person;
        private readonly DateTime now;

        // The adapter must check the live session again after waiting for the source locks.
        internal OrderIndex(Guid tenant, Guid company, ModuleActor actor, bool isSession,
            MobileWorker person, DateTimeOffset now)
        {
            if (!isSession || tenant == Guid.Empty || company == Guid.Empty || tenant != actor.TenantId ||
                actor.UserId == Guid.Empty || actor.MembershipId == Guid.Empty || !Allowed(actor, company, false) ||
                actor.MembershipId != person.MembershipId || person.EmployeeId == Guid.Empty ||
                person.BranchId == Guid.Empty || person.Revision <= 0) throw Forbidden();
            this.actor = actor;
            this.company = company;
            this.person = person;
            this.now = now.UtcDateTime;
        }

        private IndexDetail? Visible(IndexCandidate row)
        {
            var grant = row.Grant;
            var link = grant.Link;
            if (grant.Withdrawn || grant.Id == Guid.Empty || grant.Revision <= 0 ||
                grant.Revision != grant.LatestRevision || grant.Tenant != actor.TenantId ||
                grant.Company != company || grant.Branch != person.BranchId || grant.Employee != person.EmployeeId ||
                grant.EmployeeRevision != person.Revision || grant.Membership != actor.MembershipId ||
                link.UserId != actor.UserId || link.TeamId == Guid.Empty) return null;

            var current = row.Current;
            if (current.TenantId != actor.TenantId || current.CompanyId != company ||
                grant.Appointment == Guid.Empty || grant.Appointment != current.Id ||
                link.AllocationRevision <= 0 || link.AllocationRevision != current.Revision ||
                current.EndUtc <= now || current.StartUtc >= current.EndUtc ||
                !AppointmentCalendar.BookedFor(current, row.Booking, link.TeamId, person)) return null;

            var start = current.StartUtc < now ? now : current.StartUtc;
            if (row.Absences.Any(b => b.EmployeeId == person.EmployeeId &&
                b.StartUtc < current.EndUtc && b.EndUtc > start)) return null;

            if (row.Release is not { } release || release.Tenant != actor.TenantId ||
                release.Company != company || release.User != actor.UserId || release.Membership != actor.MembershipId ||
                link.CustomerId == Guid.Empty || link.ProjectId == Guid.Empty ||
                link.CustomerId != release.Customer || link.ProjectId != release.Project ||
                link.ProjectRevision <= 0 || link.ProjectRevision != release.Revision ||
                link.TaskId == Guid.Empty || link.PackageId == Guid.Empty ||
                link.OrderId == Guid.Empty || link.SiteId == Guid.Empty ||
                !Matches(release.Task, link.TaskId, link.PackageId, link.OrderId, link.SiteId, link.TeamId)) return null;

            return new(release.Revision, new(grant.Id, grant.Revision, link.AllocationRevision, link.TaskId,
                link.PackageId, link.OrderId, release.Task.OrderNumber, link.SiteId));
        }

        internal IndexDetail Detail(Guid assignmentId, IndexCandidate? row)
        {
            if (assignmentId == Guid.Empty) throw Invalid();
            if (row == null || assignmentId != row.Grant.Id) throw Missing();
            return Visible(row) ?? throw Missing();
        }

        // Input is ordered by assignment UUID. Seek inclusively so a stale cursor cannot authorize a new page.
        internal IndexPage List(IEnumerable<IndexCandidate> ordered, Guid? after = null)
        {
            if (after == Guid.Empty) throw Invalid();
            const int limit = 25;
            var items = new List<IndexItem>(limit);
            var cursor = after;
            Guid? previous = null;
            foreach (var row in ordered)
            {
                var id = row.Grant.Id;
                if (previous is Guid last && id.CompareTo(last) <= 0) throw Conflict();
                previous = id;
                if (cursor is Guid seek)
                {
                    if (id.CompareTo(seek) < 0) continue;
                    Detail(seek, row);
                    cursor = null;
                    continue;
                }
                if (Visible(row) is not { Assignment: var item }) continue;
                if (items.Count == limit) return new(items.ToArray(), items[^1].AssignmentId);
                items.Add(new(item.AssignmentId, item.AssignmentRevision, item.OrderNumber));
            }
            if (cursor.HasValue) throw Missing();
            return new(items.ToArray(), null);
        }
    }
}
