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

public interface IMobileOrders
{
    Task<MobileOrderList> List(Guid tenant, Guid company, Guid? after, CancellationToken ct);
    Task<MobileOrderDetail> Detail(Guid tenant, Guid company, Guid assignmentId, CancellationToken ct);
    Task<MobileOrderReceipt> Change(Guid tenant, Guid company, Guid appointment, Guid employee,
        ChangeMobileOrder input, CancellationToken ct);
    Task<MobileOrderPage> Read(Guid tenant, Guid company, Guid customer, Guid project, Guid? after,
        CancellationToken ct);
}

// Internal provider contracts only. Selection never transfers a project file or a list of site readers.
public sealed record ReleasedTask(Guid TaskId, Guid PackageId, Guid OrderId, string OrderNumber, Guid SiteId, bool Direct);
public delegate ReleasedTask[] MobileTasks(Guid user, Guid membership);
public sealed record MobileTaskKey(Guid Customer, Guid Project, Guid Task, Guid Site);
public sealed record MobileTaskRelease(Guid Tenant, Guid Company, Guid User, Guid Membership, Guid Customer,
    Guid Project, long Revision, ReleasedTask Task);

public interface IMobileOrderSource
{
    Task<T> WithSelection<T>(Guid tenant, Guid company, MobileTaskKey[] keys,
        Func<MobileTaskRelease[], Task<T>> read, CancellationToken ct);
    bool IsSession { get; }
    Task CheckSession(CancellationToken ct);
    Task<bool> Active(Guid tenant, Guid company, Guid user, Guid membership, CancellationToken ct);
    Task<T> WithProject<T>(Guid tenant, Guid company, Guid customer, Guid project, bool assigning,
        Func<long, MobileTasks, Task<T>> action, CancellationToken ct);
}
