using System.Globalization;
using System.Text;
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

    internal sealed record IndexCandidate(IndexGrant Grant, Appointment Current, Allocation Booking,
        MobileTaskRelease? Release, PlanningBlock[] Absences);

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

        private OwnMobileOrderCapture? Visible(IndexCandidate row)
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
                current.StartUtc.Kind != DateTimeKind.Utc || current.EndUtc.Kind != DateTimeKind.Utc ||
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

            return new(grant.Tenant, grant.Company, actor.UserId, grant.Membership, grant.Branch, grant.Employee,
                grant.EmployeeRevision, grant.Appointment, link.AllocationRevision, link.TeamId, grant.Id, grant.Revision,
                link.CustomerId, link.ProjectId, release.Revision, link.TaskId, link.PackageId, link.OrderId,
                release.Task.OrderNumber, link.SiteId, current.StartUtc, current.EndUtc, now);
        }

        internal OwnMobileOrderCapture Capture(Guid assignmentId, IndexCandidate? row)
        {
            if (assignmentId == Guid.Empty) throw Invalid();
            if (row == null || assignmentId != row.Grant.Id) throw Missing();
            return Visible(row) ?? throw Missing();
        }

        internal static MobileOrderDetail PublicDetail(OwnMobileOrderCapture capture) =>
            new(capture.ProjectRevision, new(capture.AssignmentId, capture.AssignmentRevision,
                capture.AllocationRevision, capture.TaskId, capture.PackageId, capture.OrderId,
                capture.OrderNumber, capture.SiteId));

        internal static MobileOrderLabelsDetail PublicLabels(OwnMobileOrderCapture capture, MobileSiteLabels? labels)
        {
            if (labels is null || capture.CustomerId == Guid.Empty || capture.SiteId == Guid.Empty ||
                labels.CustomerId != capture.CustomerId || labels.SiteId != capture.SiteId ||
                labels.CustomerRevision <= 0 || labels.SiteRevision <= 0 ||
                !ValidLabel(labels.CustomerName) || !ValidLabel(labels.SiteName)) throw Missing();
            var detail = PublicDetail(capture);
            return new(1, detail.ProjectRevision, detail.Assignment,
                new(labels.CustomerName, labels.CustomerRevision), new(labels.SiteName, labels.SiteRevision));
        }

        internal static MobileOrderVisitDetail PublicVisit(OwnMobileOrderCapture capture, MobileSiteLabels? labels)
        {
            var detail = PublicLabels(capture, labels);
            var start = capture.BookingStartUtc;
            if (start.Kind != DateTimeKind.Utc || start.Ticks % TimeSpan.TicksPerMinute != 0) throw Missing();

            // Convert the bound instant, not the original planning day or a wall time. Preserve
            // the actual offset even in the repeated hour at the end of daylight saving time.
            var berlin = TimeZoneInfo.ConvertTime(new DateTimeOffset(start), CalendarRules.Berlin);
            if (berlin.Year is < 2000 or > 2199 ||
                (berlin.Offset != TimeSpan.FromHours(1) && berlin.Offset != TimeSpan.FromHours(2))) throw Missing();
            const string format = "yyyy-MM-dd'T'HH:mm:sszzz";
            var visitStart = berlin.ToString(format, CultureInfo.InvariantCulture);
            if (!DateTimeOffset.TryParseExact(visitStart, format, CultureInfo.InvariantCulture, DateTimeStyles.None,
                    out var parsed) || !parsed.EqualsExact(berlin) || parsed.UtcDateTime != start) throw Missing();
            return new(2, detail.ProjectRevision, detail.Assignment, detail.Customer, detail.Site, visitStart);
        }

        private static bool ValidLabel(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 160 || value.Any(char.IsControl)) return false;
            try { _ = new UTF8Encoding(false, true).GetByteCount(value); return true; }
            catch (EncoderFallbackException) { return false; }
        }

        internal MobileOrderDetail Detail(Guid assignmentId, IndexCandidate? row) =>
            PublicDetail(Capture(assignmentId, row));

        // The enclosing adapter holds all actual source locks. This method
        // composes data only; even a successful callback cannot extend an
        // expired booking/session or convert the snapshot into authority.
        internal async Task<T> WithCapture<T>(Guid assignmentId, IndexCandidate? row,
            Func<OwnMobileOrderCapture, CancellationToken, Task<T>> read,
            Func<CancellationToken, Task> checkSession, TimeProvider clock, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var capture = Capture(assignmentId, row);
            var before = clock.GetUtcNow().UtcDateTime;
            if (before < capture.ObservedAtUtc || before >= capture.BookingEndUtc) throw Missing();
            var result = await read(capture, ct);
            ct.ThrowIfCancellationRequested();
            await checkSession(ct);
            ct.ThrowIfCancellationRequested();
            var observed = clock.GetUtcNow().UtcDateTime;
            if (observed < before || observed >= capture.BookingEndUtc) throw Missing();
            return result;
        }

        // Input is ordered by assignment UUID. Seek inclusively so a stale cursor cannot authorize a new page.
        internal MobileOrderList List(IEnumerable<IndexCandidate> ordered, Guid? after = null)
        {
            if (after == Guid.Empty) throw Invalid();
            const int limit = 25;
            var items = new List<MobileOrderSummary>(limit);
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
                if (Visible(row) is not { } item) continue;
                if (items.Count == limit) return new(items.ToArray(), items[^1].AssignmentId);
                items.Add(new(item.AssignmentId, item.AssignmentRevision, item.OrderNumber));
            }
            if (cursor.HasValue) throw Missing();
            return new(items.ToArray(), null);
        }
    }
}
