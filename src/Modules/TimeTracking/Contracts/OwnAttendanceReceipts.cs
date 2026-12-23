using System.Text.Json.Serialization;

namespace CraftOS.TimeTracking.Contracts.V1;

// A single new completed own-attendance intent. No generic payload, order,
// material, correction or monetary action is part of this contract.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DeliverOwnAttendance(Guid UserId, Guid MembershipId, Guid DeviceId,
    long CaptureRevision, long CurrentRevision, long ExpectedVersion, string? CapturedAt,
    RecordOwnTime? Time, byte[]? PublicKey, byte[]? Signature);

public sealed record OwnAttendanceReceipt(Guid TenantId, Guid CompanyId, Guid UserId, Guid MembershipId,
    Guid DeviceId, Guid OperationId, long CaptureRevision, string Digest, string State,
    long Version, Guid? TimesheetId);
public sealed record OwnAttendanceDeliveryResult(OwnAttendanceReceipt Receipt, bool Created);

public interface IOwnAttendanceReceipts
{
    Task<OwnAttendanceDeliveryResult> Deliver(Guid tenant, Guid company, DeliverOwnAttendance input, CancellationToken ct);
}

// Internal scoped bridge from TimeTracking to the host's personal Identity
// journal authority. Digest and timestamps are produced by the typed domain,
// not accepted as separate client-supplied values.
public sealed record OwnAttendanceDeliveryCheck(Guid TenantId, Guid CompanyId, Guid UserId, Guid MembershipId,
    Guid DeviceId, long CaptureRevision, long CurrentRevision, DateTimeOffset Start, DateTimeOffset End,
    DateTimeOffset CapturedAt, byte[] Digest, byte[] PublicKey, byte[] Signature);
public sealed record OwnAttendanceAuthority(Guid EmployeeId, Guid UserId, Guid MembershipId,
    Func<CancellationToken, Task> Recheck);

public interface IOwnAttendanceGuard
{
    Task<T> WithDelivery<T>(OwnAttendanceDeliveryCheck check, Func<OwnAttendanceAuthority, Task<T>> apply, CancellationToken ct);
}
