namespace CraftOS.Identity.Contracts.V1;

// Describes a local device grant. It is never accepted as an online login.
public sealed record DeviceGrant(Guid DeviceId, long Revision, DateTime RecordedAt, DateTime? ExpiresAt, string State);
public sealed record OfflineScope(Guid TenantId, Guid CompanyId, Guid UserId, Guid MembershipId, Guid SessionId);
public sealed record OfflineDirectoryView(OfflineScope Scope, int Hours, DateTime ServerTime, DeviceGrant[] Devices, Guid? Next);
public sealed record OfflineReceipt(OfflineScope Scope, Guid RequestId, DateTime ServerTime, DeviceGrant Grant);
public sealed record DeviceAuthorization(Guid RequestId, long Revision, byte[]? PublicKey, byte[]? Signature);

public interface IOfflineAccess
{
    Task<OfflineDirectoryView> Read(Guid tenant, Guid company, Guid? after, CancellationToken ct);
    Task<OfflineReceipt> Issue(Guid tenant, Guid company, Guid device, DeviceAuthorization authorization, CancellationToken ct);
    Task<OfflineReceipt> Revoke(Guid tenant, Guid company, Guid device, Guid requestId, long revision, CancellationToken ct);
}

// The host supplies the membership and opaque workplace revision stamp and time under tenancy and personnel locks.
public interface IOfflineDirectory
{
    Task<T> WithCurrent<T>(Guid tenant, Guid company, Func<Guid, string, DateTime, Task<T>> use, CancellationToken ct);
}
