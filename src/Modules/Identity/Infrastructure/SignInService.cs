using System.Security.Cryptography;
using System.Text;
using CraftOS.Identity.Contracts.V1;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

internal static class AccessKeys
{
    // PostgreSQL timestamps preserve microseconds. Return exactly the persisted expiry at issuance.
    internal static DateTime IssuedAt()
    {
        var now = DateTime.UtcNow;
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    internal static string Create(string prefix) => prefix + RandomNumberGenerator.GetHexString(64, lowercase: true);
    internal static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    internal static bool Matches(string? value, string prefix) =>
        value is { Length: 67 } && value.StartsWith(prefix, StringComparison.Ordinal) && value.Skip(3).All(char.IsAsciiHexDigit);

    internal static string Label(string? input)
    {
        if (input is null || input.Trim() is not { Length: > 0 and <= 80 } label || input.Any(char.IsControl))
            throw new AccountException(AccountError.Invalid);
        return label;
    }

    internal static void Record(this IdentityDbContext db, Guid user, Guid actor, Guid? grant, string action) =>
        db.Add(new AccessEvent(Guid.CreateVersion7(), user, actor, grant, action, DateTime.UtcNow));

    internal static async Task<UserAccount> LockAccount(this IdentityDbContext db, Guid user, CancellationToken ct)
    {
        var account = await db.Set<UserAccount>().FromSql(
            $"SELECT * FROM identity.account WHERE id = {user} FOR UPDATE").SingleOrDefaultAsync(ct);
        if (account is not { Enabled: true }) throw new AccountException(AccountError.Unauthorized);
        return account;
    }
}

public sealed class SignInService(IdentityDbContext db, PasswordHasher<string> hasher, FactorProof proof) : ISignIn
{
    public Task<LoginContext?> Authenticate(string access, CancellationToken ct)
    {
        var api = AccessKeys.Matches(access, "at_");
        if (!api && !AccessKeys.Matches(access, "ss_")) return Task.FromResult<LoginContext?>(null);
        var digest = AccessKeys.Digest(access);
        return db.Lookup<LoginContext?>(digest, async () =>
        {
            var now = DateTime.UtcNow;
            var grant = await db.Set<AccessGrant>().SingleOrDefaultAsync(g => g.Digest == digest && g.RevokedAt == null
                && g.ExpiresAt > now && g.AbsoluteEnd > now, ct);
            if (grant is null || api != grant.TenantId.HasValue) return null;
            await db.SelectActor(grant.UserId, ct);
            if (!await db.Set<UserAccount>().AnyAsync(a => a.Id == grant.UserId && a.Enabled, ct)) return null;
            var state = await db.FirstState(grant.UserId, ct);
            if (state == FirstAccountState.Isolated || (api && state == FirstAccountState.Enrolling)) return null;
            // Confirmation may have retired the initially observed grant between
            // the two reads. Never upgrade that grant to an ordinary session.
            if (state == FirstAccountState.Confirmed && !await db.Set<AccessGrant>().AnyAsync(g =>
                g.Id == grant.Id && g.Digest == digest && g.RevokedAt == null, ct)) return null;
            return new LoginContext(grant.UserId, false, api ? AccessKind.ApiToken : AccessKind.Session,
                grant.Id, grant.TenantId, grant.MembershipId) { EnrollmentOnly = state == FirstAccountState.Enrolling };
        }, ct);
    }

    public Task<SignedIn> Activate(string? code, string? password, string? device, CancellationToken ct)
    {
        if (!AccessKeys.Matches(code, "ac_")) throw new AccountException(AccountError.Unauthorized);
        var digest = AccessKeys.Digest(code!);
        var label = AccessKeys.Label(device);
        return db.Lookup(digest, async () =>
        {
            var id = await db.Set<LoginKey>().Where(k => k.CodeDigest == digest).Select(k => k.UserId).SingleOrDefaultAsync(ct);
            if (id == Guid.Empty) throw new AccountException(AccountError.Unauthorized);
            await db.SelectActor(id, ct);
            var account = await db.LockAccount(id, ct);
            var key = await db.Set<LoginKey>().SingleOrDefaultAsync(k => k.UserId == id && k.CodeDigest == digest, ct);
            if (key?.ActivateBefore is not DateTime end || end <= DateTime.UtcNow ||
                !await db.Database.SqlQuery<bool>($"""
                    SELECT identity.first_activation_matches({id}, {digest}, {end}, {key.Revision}) AS "Value"
                    """).SingleAsync(ct)) throw new AccountException(AccountError.Unauthorized);

            var phrase = ValidatePassword(password, account);
            db.Entry(key).CurrentValues.SetValues(key with { PasswordHash = hasher.HashPassword(account.Handle, phrase),
                CodeDigest = null, ActivateBefore = null, Revision = checked(key.Revision + 1) });
            db.Record(id, id, null, "login.activated");
            return await CreateSession(db, id, label, ct, activationDeadline: end);
        }, ct);
    }

    public Task<SignedIn> SignIn(string? handle, string? password, string? device, string? code, CancellationToken ct)
    {
        var name = handle?.Trim().ToLowerInvariant();
        if (name is not { Length: >= 3 and <= 48 } || name.Any(char.IsControl) || password is not { Length: > 0 and <= 512 })
            throw new AccountException(AccountError.Unauthorized);
        var label = AccessKeys.Label(device);
        return db.Lookup(name, async () =>
        {
            var id = await db.Set<UserAccount>().Where(a => a.Handle == name && a.Enabled).Select(a => a.Id).SingleOrDefaultAsync(ct);
            if (id == Guid.Empty) throw new AccountException(AccountError.Unauthorized);
            await db.SelectActor(id, ct);
            var key = await db.Set<LoginKey>().SingleOrDefaultAsync(k => k.UserId == id, ct);
            if (key?.PasswordHash is not string hash || hasher.VerifyHashedPassword(name, hash, password.Normalize()) ==
                PasswordVerificationResult.Failed) throw new AccountException(AccountError.Unauthorized);
            await db.LockAccount(id, ct);
            if (!await db.Set<LoginKey>().AnyAsync(k => k.UserId == id && k.Revision == key.Revision, ct))
                throw new AccountException(AccountError.Unauthorized);
            await proof.RequireTotp(id, code, ct);
            return await CreateSession(db, id, label, ct);
        }, ct);
    }

    private static string ValidatePassword(string? password, UserAccount account)
    {
        if (password is not { Length: > 0 and <= 512 }) throw new AccountException(AccountError.Invalid);
        var value = password.Normalize();
        if (value.EnumerateRunes().Count() is < 15 or > 256 || value.Trim().Length == 0
            || value.Distinct().Count() == 1 || value.Equals(account.Handle, StringComparison.OrdinalIgnoreCase)
            || value.Equals(account.DisplayName, StringComparison.OrdinalIgnoreCase))
            throw new AccountException(AccountError.Invalid);
        return value;
    }

    internal static async Task<SignedIn> CreateSession(IdentityDbContext db, Guid userId, string device, CancellationToken ct,
        DateTime? activationDeadline = null)
    {
        // This is the common path for local, passkey and external sessions. Before
        // confirmation only the original, one-time password activation may enter.
        var state = await db.FirstState(userId, ct);
        if (state == FirstAccountState.Isolated || (state == FirstAccountState.Enrolling && activationDeadline is null)
            || (state == FirstAccountState.Confirmed && activationDeadline is not null))
            throw new AccountException(AccountError.Unauthorized);
        var secret = AccessKeys.Create("ss_");
        var now = AccessKeys.IssuedAt();
        var deadline = state == FirstAccountState.Enrolling ? activationDeadline : null;
        if (deadline <= now) throw new AccountException(AccountError.Unauthorized);
        var grant = new AccessGrant(Guid.CreateVersion7(), userId, device, AccessKeys.Digest(secret), now,
            deadline ?? now.AddMinutes(30), deadline ?? now.AddHours(12), null, null, null);
        db.Add(grant);
        db.Record(userId, userId, grant.Id, "session.created");
        await db.SaveChangesAsync(ct);
        return new(secret, grant.Id, grant.ExpiresAt, grant.AbsoluteEnd)
            { EnrollmentOnly = state == FirstAccountState.Enrolling };
    }
}
