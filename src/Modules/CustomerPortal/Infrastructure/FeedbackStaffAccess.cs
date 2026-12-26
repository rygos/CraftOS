using CraftOS.CRM.Contracts.V1;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.CustomerPortal;

// Trusted server port, deliberately not wired to the Host or a request model.
// The provider must keep the current tenant membership, effective permissions
// and one active employee assignment stable until the callback has returned.
// A cached eligibility flag, API token or owner bypass cannot supply this port.
internal interface IFeedbackStaffAccess
{
    Task<T> WithCurrentEmployee<T>(Guid tenant, Guid company,
        Func<FeedbackStaff, Task<T>> action, CancellationToken ct);
}

internal sealed record FeedbackStaff(Guid TenantId, Guid CompanyId, Guid UserId, Guid MembershipId,
    Guid EmployeeId, Guid EmployeeMembershipId, bool Active, bool Creator, IReadOnlyCollection<string> Effective)
{
    internal bool Authorized(Release scope, Guid sessionUser) =>
        !Creator && Active && UserId != Guid.Empty && UserId == sessionUser && TenantId == scope.TenantId &&
        CompanyId == scope.CompanyId && MembershipId != Guid.Empty && EmployeeId != Guid.Empty &&
        EmployeeMembershipId == MembershipId &&
        Effective.Contains("portal.feedback.invite", StringComparer.Ordinal) &&
        Effective.Contains("crm.customers.read", StringComparer.Ordinal) &&
        Effective.Contains("projects.orders.read", StringComparer.Ordinal) &&
        Effective.Contains("crm.feedback.read", StringComparer.Ordinal) &&
        Effective.Contains("portal.cases.share", StringComparer.Ordinal);

    internal bool Matches(CustomerScope current) =>
        !current.Creator && current.TenantId == TenantId && current.ActorId == UserId &&
        current.MembershipId == MembershipId && current.Companies.Count(c => c.Id == CompanyId) == 1 &&
        current.Rights.Activity is { ReadOrders: true, ReadFeedback: true, ShareCase: true };

    public override string ToString() => nameof(FeedbackStaff);
}
