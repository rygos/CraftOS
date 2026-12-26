namespace CraftOS.Identity.Contracts.V1;

public enum AccessKind { Development, Session, ApiToken }
public sealed record LoginContext(Guid UserId, bool CanManageUsers, AccessKind Kind, Guid AccessId, Guid? TenantId, Guid? MembershipId)
{
    public bool EnrollmentOnly { get; init; }
}
public sealed record SignedIn(string Access, Guid SessionId, DateTime ExpiresAt, DateTime AbsoluteEnd)
{
    // Keep the existing four-field contract for every regular session.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool EnrollmentOnly { get; init; }
}
public sealed record SessionView(Guid Id, string Device, DateTime IssuedAt, DateTime ExpiresAt, DateTime AbsoluteEnd, bool Current);
public sealed record ActivationCode(string Code, DateTime ExpiresAt);
public sealed record TokenView(Guid Id, string Name, Guid TenantId, string Scope, DateTime ExpiresAt);
public sealed record IssuedToken(TokenView Token, string Secret);

public interface ILoginActor : IUserActor
{
    AccessKind Kind { get; }
    Guid AccessId { get; }
    string? AccessDigest { get; }
}

public interface ISignIn
{
    Task<LoginContext?> Authenticate(string access, CancellationToken ct);
    Task<SignedIn> Activate(string? code, string? password, string? device, CancellationToken ct);
    Task<SignedIn> SignIn(string? handle, string? password, string? device, string? code, CancellationToken ct);
}

public interface ISessions
{
    Task<ActivationCode> IssueActivation(Guid userId, CancellationToken ct);
    Task<SessionView[]> List(CancellationToken ct);
    Task<SignedIn> Renew(CancellationToken ct);
    Task Revoke(Guid sessionId, CancellationToken ct);
    Task<TokenView[]> ListTokens(Guid tenantId, Guid membershipId, CancellationToken ct);
    Task<IssuedToken> IssueToken(Guid tenantId, Guid membershipId, string? name, int hours, CancellationToken ct);
    Task<IssuedToken> RotateToken(Guid tenantId, Guid membershipId, Guid tokenId, CancellationToken ct);
    Task RevokeToken(Guid tenantId, Guid membershipId, Guid tokenId, CancellationToken ct);
}
