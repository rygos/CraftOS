using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Identity.Contracts.V1;
using CraftOS.TimeTracking.Contracts.V1;

namespace CraftOS.Host;

// Both rights sets are necessary. This path does not change the existing
// offline grant eligibility or add any role/permission.
internal sealed class OfflineAttendanceDirectory(ILoginActor actor, ITenantGate gate,
    IOwnAttendanceWorkplace staff) : IOfflineAttendanceDirectory
{
    public Task<T> WithCurrent<T>(Guid tenant, Guid company, Func<Guid, Guid, string, Task<T>> use, CancellationToken ct)
    {
        if (actor.Kind != AccessKind.Session) throw new AccountException(AccountError.Forbidden);
        return gate.WithActor(tenant, current =>
        {
            if (!OfflineDirectory.Allowed(current, actor) || !current.Can(PermissionNames.ReadOwnTimes) ||
                !current.Can(PermissionNames.RecordOwnTimes)) throw ModuleException.Forbidden();
            // Avoid reentering the same scoped HR DbContext. The one personal
            // employee reference is produced by the already held HR callback.
            return staff.WithOwnAttendanceWorkplace(tenant, company,
                (employee, stamp) => use(current.MembershipId, employee, stamp), ct);
        }, ct);
    }
}

internal sealed class OfflineAttendanceGuard(IOfflineAttendanceAccess access) : IOwnAttendanceGuard
{
    public Task<T> WithDelivery<T>(OwnAttendanceDeliveryCheck check,
        Func<OwnAttendanceAuthority, Task<T>> apply, CancellationToken ct) =>
        access.WithDelivery(new(check.TenantId, check.CompanyId, check.UserId, check.MembershipId, check.DeviceId,
            check.CaptureRevision, check.CurrentRevision, check.Start, check.End, check.CapturedAt,
            check.Digest, check.PublicKey, check.Signature), authority =>
        {
            if (authority.Scope.TenantId != check.TenantId || authority.Scope.CompanyId != check.CompanyId ||
                authority.Scope.UserId != check.UserId || authority.Scope.MembershipId != check.MembershipId)
                throw ModuleException.Forbidden();
            return apply(new(authority.EmployeeId, authority.Scope.UserId, authority.Scope.MembershipId, authority.Recheck));
        }, ct);
}
