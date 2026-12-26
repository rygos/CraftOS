using System.Text.Json.Serialization;

namespace CraftOS.Identity.Contracts.V1;

public sealed record UserView(Guid Id, string Handle, string DisplayName, bool Enabled, long Revision);
public sealed record MyProfile(UserView Account, string Theme, string Density, bool CanManageUsers)
{
    // Display hint only. The server verifies the proof on each operation.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanAdministerAccounts => AccountAdministrationUntil is not null;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? AccountAdministrationUntil { get; init; }
}
public sealed record UserPage(UserView[] Accounts, bool HasMore);

public enum AccountError { Unauthorized, Invalid, NotFound, Forbidden, Conflict }
public sealed class AccountException(AccountError error) : Exception
{
    public AccountError Error { get; } = error;
}

public interface IUserActor
{
    Guid UserId { get; }
    bool CanManageUsers { get; }
}

public interface IUsers
{
    Task<MyProfile> ReadProfile(CancellationToken ct);
    Task<MyProfile> UpdateProfile(long revision, string? displayName, string? theme, string? density, CancellationToken ct);
    Task<UserPage> List(string? search, int? offset, CancellationToken ct);
    Task<UserView> Create(string? handle, string? displayName, CancellationToken ct);
    Task<UserView> Update(Guid userId, long revision, string? displayName, bool? enabled, CancellationToken ct);
}

public sealed record MemberAccountLabel(string DisplayName, string Handle);

public interface IAccountRegistry
{
    Task<bool> AcceptDevelopmentAccount(Guid actorId, Guid[] accountIds, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, string>> ActiveNames(Guid actorId, Guid[] members, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, MemberAccountLabel>> ActiveMemberLabels(Guid actorId, Guid[] members, CancellationToken ct);
    Task<bool> IsEnabled(Guid actorId, Guid id, CancellationToken ct);
}
