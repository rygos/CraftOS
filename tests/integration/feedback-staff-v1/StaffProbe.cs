using System.Security.Cryptography;
using CraftOS.CRM.Contracts.V1;
using CraftOS.CustomerPortal;
using CraftOS.CustomerPortal.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.PostgreSql.Tests;

// Included only in the isolated test output. No presentation or delivery of
// secrets. This observer keeps a single process register for the rehearsal.
public sealed class StaffProbe
{
    private readonly FeedbackLinkProcess process = new(TimeProvider.System);
    private readonly byte[] digest = RandomNumberGenerator.GetBytes(DigestBytes);
    private Guid invitation;

    public bool Confirmed => process.Resolve(digest) is not null;
    public static (int, int) LockKey(Release scope) => FeedbackReleaseLock.Key(scope.TenantId, scope.GrantId);

    public async Task Apply(CustomerPortalDbContext portal, IPortalPrincipal actor, ICustomerLink customers,
        IOrderRegister orders, FeedbackStaffAccess access, Release scope, bool revoke, CancellationToken ct)
    {
        var service = new CaseService(portal, actor, customers, orders, null!, null!)
        {
            FeedbackProcess = process,
            FeedbackAccess = access
        };
        if (revoke) await service.RevokeFeedback(scope, invitation, Guid.NewGuid(), ct);
        else invitation = await service.IssueFeedback(scope, Guid.NewGuid(), digest, null, ct);
    }
}
