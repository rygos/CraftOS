using CraftOS.Context;
using CraftOS.CustomerPortal;
using CraftOS.HumanResources;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Identity;
using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.Host;

// Unregistered. Construct only after authentication, with the same request's
// gate for HR, CRM and orders. The portal owns the outer release transaction
// and invokes the final Identity check inside its active customer callback.
internal sealed class FeedbackStaffAdapter(RequestActor actor, TenantGate gate, EmployeeDirectory employees,
    DbContextOptions<IdentityDbContext> identity) : FeedbackStaffAccess
{
    private readonly IFeedbackSession session = new FeedbackSession(identity, actor);

    protected override Task WithCurrentEmployee(Release release,
        Func<FeedbackStaff, Func<CancellationToken, Task>, Task> complete, CancellationToken ct)
    {
        if (actor.Kind != AccessKind.Session || actor.UserId == Guid.Empty || actor.AccessId == Guid.Empty ||
            actor.TokenTenantId != null || actor.TokenMembershipId != null || !gate.CanEnterFeedback(actor))
            throw ModuleException.Forbidden();

        return gate.WithActor(release.TenantId, async current =>
        {
            // TenantGate resolved the current effective policy under the membership
            // lock. Exclude the creator before Can, which otherwise bypasses policy.
            if (current.Owner || current.UserId != actor.UserId || current.TenantId != release.TenantId ||
                current.MembershipId == Guid.Empty || current.Companies.Count(c => c.Id == release.CompanyId) != 1)
                throw ModuleException.Forbidden();
            var checks = new Checks(current.Can(PermissionNames.InviteFeedback), current.Can(PermissionNames.ReadCustomers),
                current.Can(PermissionNames.ReadOrders), current.Can(PermissionNames.ReadFeedback),
                current.Can(PermissionNames.ShareCase));
            if (!checks.All) throw ModuleException.Forbidden();

            await ((IFeedbackEmployee)employees).WithCurrentFeedbackEmployee(current.TenantId, release.CompanyId,
                current.UserId, current.MembershipId, employee =>
                    session.WithFeedbackSession(current.UserId, recheck =>
                        complete(new(current.TenantId, release.CompanyId, current.UserId, current.MembershipId,
                            employee, current.MembershipId, true, current.Owner, checks), recheck), ct), ct);
            return true;
        }, ct);
    }
}
