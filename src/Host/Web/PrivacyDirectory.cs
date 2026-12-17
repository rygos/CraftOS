using CraftOS.Identity.Contracts.V1;
using CraftOS.Tenancy.Contracts.V1;

namespace CraftOS.Host;

internal sealed class PrivacyDirectory(IPersonalMembership directory) : IPrivacyDirectory
{
    public Task<T> WithSubject<T>(Guid tenantId, Func<PrivacyMembership, Task<T>> read, CancellationToken ct) =>
        directory.WithOwnMembership(tenantId, member => read(new PrivacyMembership(
            member.TenantId, member.TenantName, member.MembershipId, member.Creator,
            member.Grants.Select(g => new PrivacyCompany(g.CompanyId, g.CompanyName, g.LegalForm, g.Seat)).ToArray())), ct);
}
