namespace CraftOS.Identity.Contracts.V1;

public sealed record PrivacyCompany(Guid Id, string Name, string LegalFormAccess, string SeatAccess);
public sealed record PrivacyMembership(Guid TenantId, string TenantName, Guid MembershipId, bool Creator, PrivacyCompany[] Companies);

public interface IPrivacyDirectory
{
    Task<T> WithSubject<T>(Guid tenantId, Func<PrivacyMembership, Task<T>> read, CancellationToken ct);
}

public sealed record PersonalProfile(string Handle, string DisplayName, string Theme, string Density, long Revision);
public sealed record Retention(string Reason, DateOnly ReviewOn);
public sealed record PersonalToken(Guid Id, string Label, DateTime IssuedAt, DateTime ExpiresAt, DateTime? RevokedAt, Retention? Hold);
public sealed record PersonalRights(string[] Roles, string[] Allow, string[] Deny, string[] Effective);
public sealed record PersonalCopy(Guid UserId, string Scope, PrivacyMembership Membership, PersonalRights Rights,
    PersonalProfile? Profile, PersonalToken[] Tokens, string[] Retained);
public sealed record Disclosure(Guid CaseId, PersonalCopy Copy, string Ticket, DateTime ExpiresAt);
public sealed record Erasure(Guid CaseId, int Removed, int Blocked, bool ProfileReset, string[] Retained);

public interface IPrivacy
{
    Task<Disclosure> Disclose(Guid tenantId, string? scope, string? password, string? code, CancellationToken ct);
    Task<Erasure> Erase(Guid tenantId, string? scope, string? ticket, bool confirm, CancellationToken ct);
}
