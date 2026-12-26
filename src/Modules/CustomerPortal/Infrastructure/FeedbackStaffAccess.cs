using CraftOS.CRM.Contracts.V1;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.CustomerPortal;

// Provider boundary for the trusted composition root. No public method, DTO,
// registration, access to portal internals or independently reusable permit.
public abstract class FeedbackStaffAccess
{
    protected internal abstract Task WithCurrentEmployee(Release release,
        Func<FeedbackStaff, Func<CancellationToken, Task>, Task> complete, CancellationToken ct);

    protected internal readonly record struct Checks(bool InviteFeedback, bool ReadCustomers,
        bool ReadOrders, bool ReadFeedback, bool ShareCase)
    {
        public bool All => InviteFeedback && ReadCustomers && ReadOrders && ReadFeedback && ShareCase;
        public override string ToString() => nameof(Checks);
    }

    protected internal sealed record FeedbackStaff(Guid TenantId, Guid CompanyId, Guid UserId, Guid MembershipId,
        Guid EmployeeId, Guid EmployeeMembershipId, bool Active, bool Creator, Checks Effective)
    {
        internal bool Authorized(Release scope, Guid sessionUser) =>
            !Creator && Active && UserId != Guid.Empty && UserId == sessionUser && TenantId == scope.TenantId &&
            CompanyId == scope.CompanyId && MembershipId != Guid.Empty && EmployeeId != Guid.Empty &&
            EmployeeMembershipId == MembershipId && Effective.All;

        internal bool Matches(CustomerScope current) =>
            !current.Creator && current.TenantId == TenantId && current.ActorId == UserId &&
            current.MembershipId == MembershipId && current.Companies.Count(c => c.Id == CompanyId) == 1 &&
            current.Rights.Activity is { ReadOrders: true, ReadFeedback: true, ShareCase: true };

        public override string ToString() => nameof(FeedbackStaff);
    }
}
