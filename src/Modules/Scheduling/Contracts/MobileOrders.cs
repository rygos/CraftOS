using System.Text.Json.Serialization;

namespace CraftOS.Scheduling.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MobileOrderLink(long AllocationRevision, Guid? TeamId, Guid UserId, Guid CustomerId,
    Guid ProjectId, long ProjectRevision, Guid TaskId, Guid PackageId, Guid OrderId, Guid SiteId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeMobileOrder(Guid RequestId, [property: JsonRequired] long Revision, Guid BranchId,
    [property: JsonRequired] bool Withdraw, MobileOrderLink? Link);

public sealed record MobileOrderReceipt(long Revision, bool Withdrawn);
public sealed record MobileOrderItem(Guid AssignmentId, long AssignmentRevision, long AllocationRevision,
    Guid TaskId, Guid PackageId, Guid OrderId, string OrderNumber, Guid SiteId);
public sealed record MobileOrderPage(long? ProjectRevision, MobileOrderItem[] Items, Guid? Next);

public sealed record MobileOrderSummary(Guid AssignmentId, long AssignmentRevision, string OrderNumber);
public sealed record MobileOrderList(MobileOrderSummary[] Items, Guid? Next);
public sealed record MobileOrderDetail(long ProjectRevision, MobileOrderItem Assignment);
// Separate versioned read projection; the existing List/Detail wire shape is unchanged.
public sealed record MobileOrderLabel(string Name, long Revision);
public sealed record MobileOrderLabelsDetail(int SchemaVersion, long ProjectRevision, MobileOrderItem Assignment,
    MobileOrderLabel Customer, MobileOrderLabel Site);

public sealed record DispatchSelection(long AllocationRevision, Guid CustomerId, Guid ProjectId,
    long ProjectRevision, Guid TaskId);
public sealed record DispatchCandidate(Guid EmployeeId, Guid UserId, long HeadRevision, string HeadState);
public sealed record DispatchPreview(Guid AppointmentId, long AllocationRevision, Guid BranchId, Guid? TeamId,
    Guid CustomerId, Guid ProjectId, long ProjectRevision, Guid TaskId, Guid PackageId, Guid OrderId, Guid SiteId,
    DispatchCandidate[] Candidates);

public interface IMobileOrders
{
    Task<DispatchPreview> Preview(Guid tenant, Guid company, Guid appointment, DispatchSelection selection,
        CancellationToken ct);
    Task<MobileOrderList> List(Guid tenant, Guid company, Guid? after, CancellationToken ct);
    Task<MobileOrderDetail> Detail(Guid tenant, Guid company, Guid assignmentId, CancellationToken ct);
    Task<MobileOrderLabelsDetail> Labels(Guid tenant, Guid company, Guid assignmentId, CancellationToken ct);
    Task<MobileOrderReceipt> Change(Guid tenant, Guid company, Guid appointment, Guid employee,
        ChangeMobileOrder input, CancellationToken ct);
    Task<MobileOrderPage> Read(Guid tenant, Guid company, Guid customer, Guid project, Guid? after,
        CancellationToken ct);
}

// Internal server-side snapshot, not an access token, device grant or business
// authorization. Never serialize it as the public List/Detail DTO. The optional
// team describes the actual booked link (not every team the person belongs to).
public sealed record OwnMobileOrderCapture(Guid TenantId, Guid CompanyId, Guid UserId, Guid MembershipId,
    Guid BranchId, Guid EmployeeId, long EmployeeRevision, Guid AppointmentId, long AllocationRevision,
    Guid? TeamId, Guid AssignmentId, long AssignmentRevision, Guid CustomerId, Guid ProjectId,
    long ProjectRevision, Guid TaskId, Guid PackageId, Guid OrderId, string OrderNumber, Guid SiteId,
    DateTime BookingStartUtc, DateTime BookingEndUtc, DateTime ObservedAtUtc);

// Internal bounded read composition only, under the existing source locks.
// A callback must not perform writes, publish results, re-enter source modules
// or use retained snapshots as authority. Only the returned result, after the
// final session/time check, may leave this operation. No public route/DI yet.
public interface IMobileOrderCapture
{
    Task<T> WithExactOwnAssignment<T>(Guid tenant, Guid company, Guid assignmentId,
        Func<OwnMobileOrderCapture, CancellationToken, Task<T>> read, CancellationToken ct);
}

// Internal provider contracts only. Selection never transfers a project file or a list of site readers.
public sealed record ReleasedTask(Guid TaskId, Guid PackageId, Guid OrderId, string OrderNumber, Guid SiteId, bool Direct);
public delegate ReleasedTask[] MobileTasks(Guid user, Guid membership);
public sealed record MobileTaskKey(Guid Customer, Guid Project, Guid Task, Guid Site);
public sealed record MobileSiteLabels(Guid CustomerId, Guid SiteId, string CustomerName, long CustomerRevision,
    string SiteName, long SiteRevision);
public sealed record MobileTaskRelease(Guid Tenant, Guid Company, Guid User, Guid Membership, Guid Customer,
    Guid Project, long Revision, ReleasedTask Task, MobileSiteLabels? Labels = null);

public interface IMobileOrderSource
{
    Task<T> WithLabelSelection<T>(Guid tenant, Guid company, MobileTaskKey key,
        Func<MobileTaskRelease[], Task<T>> read, CancellationToken ct);
    Task<T> WithSelection<T>(Guid tenant, Guid company, MobileTaskKey[] keys,
        Func<MobileTaskRelease[], Task<T>> read, CancellationToken ct);
    bool IsSession { get; }
    Task CheckSession(CancellationToken ct);
    Task<Guid?> ResolveExactUser(Guid tenant, Guid company, Guid membership, CancellationToken ct);
    Task<bool> Active(Guid tenant, Guid company, Guid user, Guid membership, CancellationToken ct);
    Task<T> WithProject<T>(Guid tenant, Guid company, Guid customer, Guid project, bool assigning,
        Func<long, MobileTasks, Task<T>> action, CancellationToken ct);
}
