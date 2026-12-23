using System.Text.Json.Serialization;

namespace CraftOS.TimeTracking.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReceivePeriod([property: JsonRequired] long Version);
public sealed record PeriodDeliveryItem(Guid Id, string Month, long Version, Guid? PreviousId,
    Guid? ReceiptId, DateTime? ReceivedAt, DateTime? RetryAfter);
public sealed record PeriodDeliveryPage(PeriodDeliveryItem[] Items, Guid? Next);
public sealed record DeliveredPeriod(Guid Id, long Version, Guid ReceiptId, DateTime ReceivedAt);

public interface IPeriodDeliveries
{
    Task<PeriodDeliveryPage> Payroll(Guid tenant, Guid company, Guid? after, CancellationToken ct);
    Task<PeriodDeliveryPage> Projects(Guid tenant, Guid company, Guid? after, CancellationToken ct);
    Task<DeliveredPeriod> ReceivePayroll(Guid tenant, Guid company, Guid id, ReceivePeriod input, CancellationToken ct);
    Task<DeliveredPeriod> ReceiveProjects(Guid tenant, Guid company, Guid id, ReceivePeriod input, CancellationToken ct);
}

// Internal ports, never public request bodies. The adapter can only deliver to the named destination.
public sealed record ReleasedMonth(Guid Id, Guid SeriesId, string Month, long Version, Guid? PreviousId);
public sealed record ReleasedPayroll(ReleasedMonth Reference, Guid EmployeeId, long Work, long Travel, long Break, long Gaps);
public sealed record ReleasedAllocation(Guid AllocationId, Guid ProjectId, long ProjectRevision, Guid OrderId, Guid TaskId,
    bool Billable, long Ticks);
public sealed record ReleasedProjects(ReleasedMonth Reference, IReadOnlyList<ReleasedAllocation> Lines);
public sealed record InternalReceipt(Guid Id, Guid PeriodId, DateTime ReceivedAt);

public interface IPeriodRecipients
{
    void ReportInvalidProjection();
    Task<InternalReceipt> Payroll(Guid tenant, Guid company, Guid branch, ReleasedPayroll input, CancellationToken ct);
    Task<InternalReceipt> Projects(Guid tenant, Guid company, Guid branch, ReleasedProjects input, CancellationToken ct);
    Task<bool> ProjectsVisible(Guid tenant, Guid company, Guid branch, ReleasedProjects input, CancellationToken ct);
}

public interface IPeriodDeliveryScope
{
    Task CheckSession(CancellationToken ct);

    Task<Guid?> Branch(Guid tenant, Guid company, CancellationToken ct);
    Task<bool> Matches(Guid tenant, Guid company, Guid branch, Guid employee, Guid user, Guid membership,
        Guid? projectPeriod, CancellationToken ct);
}
