namespace CraftOS.Identity.Contracts.V1;

// Internal host contract, never a body bound directly from a public request.
// The host supplies the digest of the parsed, immutable typed attendance
// operation and the corresponding exact timestamps and profile.
public sealed record OfflineAttendanceDelivery(Guid TenantId, Guid CompanyId, Guid UserId,
    Guid MembershipId, Guid DeviceId, long CaptureRevision, long CurrentRevision,
    DateTimeOffset Start, DateTimeOffset End, DateTimeOffset CapturedAt,
    byte[] Digest, byte[] PublicKey, byte[] Signature);

// The personal workplace callback holds tenancy and HR locks, includes
// existing offline device rights plus own attendance read/write, and resolves
// the single current person. No arbitrary personnel lookup is offered.
public interface IOfflineAttendanceDirectory
{
    Task<T> WithCurrent<T>(Guid tenant, Guid company,
        Func<Guid, Guid, string, Task<T>> use, CancellationToken ct);
}

// Callback-scoped authorization only. Recheck must execute after waiting on the
// destination person lock and before inspecting a receipt or changing times.
// It does not expose a key digest, historical journal or credential.
public sealed record OfflineAttendanceAuthority(Guid EmployeeId, OfflineScope Scope,
    Func<CancellationToken, Task> Recheck);

public interface IOfflineAttendanceAccess
{
    Task<T> WithDelivery<T>(OfflineAttendanceDelivery delivery,
        Func<OfflineAttendanceAuthority, Task<T>> apply, CancellationToken ct);
}
