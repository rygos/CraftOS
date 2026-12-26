using CraftOS.Identity.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

public sealed class UserService(IdentityDbContext db, IUserActor actor) : IUsers
{
    private const int PageSize = 25;

    public Task<MyProfile> ReadProfile(CancellationToken ct) =>
        db.Run(actor.UserId, false, async () =>
        {
            var account = await Load(actor.UserId, ct);
            return new MyProfile(View(account), account.Theme, account.Density, actor.CanManageUsers);
        }, ct);

    public Task<MyProfile> UpdateProfile(long revision, string? displayName, string? theme, string? density, CancellationToken ct) =>
        db.Run(actor.UserId, false, async () =>
        {
            if (theme is not ("light" or "dark" or "system") || density is not ("standard" or "compact"))
                throw new AccountException(AccountError.Invalid);
            var current = await Load(actor.UserId, ct);
            if (revision != current.Revision) throw new AccountException(AccountError.Conflict);
            // Old clients may still send the current display name. Changes
            // belong exclusively to the audited platform administration path,
            // even when the caller can administer their own account.
            if (displayName is not null && Name(displayName) != current.DisplayName)
                throw new AccountException(AccountError.Forbidden);
            var updated = current with { Theme = theme, Density = density };
            var saved = await Save(current, updated, revision, "account.profile", ct);
            return new MyProfile(saved, theme, density, actor.CanManageUsers);
        }, ct);

    public Task<UserPage> List(string? search, int? offset, CancellationToken ct) =>
        Manage(async () =>
        {
            var term = search?.Trim().ToLowerInvariant();
            if (offset is < 0 or > 1000000 || term?.Length > 120 || search?.Any(char.IsControl) == true)
                throw new AccountException(AccountError.Invalid);
            var query = db.Set<UserAccount>().AsNoTracking();
            if (!string.IsNullOrEmpty(term))
                query = query.Where(a => a.Handle.Contains(term) || a.DisplayName.ToLower().Contains(term));
            var users = await query.OrderBy(a => a.Handle).Skip(offset ?? 0).Take(PageSize + 1)
                .Select(a => new UserView(a.Id, a.Handle, a.DisplayName, a.Enabled, a.Revision)).ToArrayAsync(ct);
            return new UserPage(users.Take(PageSize).ToArray(), users.Length > PageSize);
        }, ct);

    public Task<UserView> Create(string? handle, string? displayName, CancellationToken ct) =>
        Manage(async () =>
        {
            var account = NewAccount(Guid.CreateVersion7(), handle, displayName);
            db.Add(account);
            return await Record(account, "account.created", ct);
        }, ct);

    public Task<UserView> Update(Guid userId, long revision, string? displayName, bool? enabled, CancellationToken ct) =>
        Manage(async () =>
        {
            if (enabled is null) throw new AccountException(AccountError.Invalid);
            if (userId == actor.UserId && !enabled.Value) throw new AccountException(AccountError.Conflict);
            // The handoff reader holds shared status locks until the independent
            // recipient commit. Acquire this before loading the account revision.
            await db.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtext('craftos.account_status'), hashtext({userId.ToString("N")}))", ct);
            var current = await Load(userId, ct);
            var updated = current with { DisplayName = Name(displayName), Enabled = enabled.Value };
            var action = current.Enabled == updated.Enabled ? "account.renamed"
                : updated.Enabled ? "account.enabled" : "account.suspended";
            var saved = await Save(current, updated, revision, action, ct);
            if (!updated.Enabled)
            {
                var now = DateTime.UtcNow;
                await db.Set<AccessGrant>().Where(g => g.UserId == userId && g.RevokedAt == null)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(g => g.RevokedAt, now), ct);
                await db.Set<LoginKey>().Where(k => k.UserId == userId && k.PasswordHash == null).ExecuteDeleteAsync(ct);
                db.Record(userId, actor.UserId, null, "access.suspended");
                await db.SaveChangesAsync(ct);
            }
            return saved;
        }, ct);

    private Task<T> Manage<T>(Func<Task<T>> execute, CancellationToken ct) => actor.CanManageUsers
        ? db.Run(actor.UserId, true, execute, ct)
        : throw new AccountException(AccountError.Forbidden);

    private async Task<UserAccount> Load(Guid id, CancellationToken ct) =>
        await db.Set<UserAccount>().SingleOrDefaultAsync(a => a.Id == id, ct) ?? throw new AccountException(AccountError.NotFound);

    private Task<UserView> Save(UserAccount current, UserAccount updated, long revision, string action, CancellationToken ct)
    {
        if (revision != current.Revision) throw new AccountException(AccountError.Conflict);
        var next = updated with { Revision = checked(revision + 1) };
        db.Entry(current).CurrentValues.SetValues(next);
        return Record(next, action, ct);
    }

    private async Task<UserView> Record(UserAccount account, string action, CancellationToken ct)
    {
        db.Add(new UserChange(account.Id, account.Revision, actor.UserId, action, DateTime.UtcNow));
        await db.SaveChangesAsync(ct);
        return View(account);
    }

    private static UserView View(UserAccount account) =>
        new(account.Id, account.Handle, account.DisplayName, account.Enabled, account.Revision);

    internal static UserAccount NewAccount(Guid id, string? handle, string? displayName)
    {
        var value = handle?.Trim().ToLowerInvariant();
        if (value is not { Length: >= 3 and <= 48 } || !char.IsAsciiLetter(value[0])
            || value.StartsWith("dev-", StringComparison.Ordinal)
            || value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-')))
            throw new AccountException(AccountError.Invalid);
        return new UserAccount(id, value, Name(displayName), "light", "standard", true, 1);
    }

    private static string Name(string? input)
    {
        var name = input?.Trim();
        if (input is null || name is not { Length: >= 1 and <= 120 } || input.Any(char.IsControl))
            throw new AccountException(AccountError.Invalid);
        return name;
    }
}
