using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Identity.Contracts.V1;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OtpNet;

namespace CraftOS.Identity;

internal sealed record FactorState(Guid Id, Guid? User, Guid? Session, string Payload, DateTime ExpiresAt);

public sealed class FactorProof(IdentityDbContext db, IDataProtectionProvider keys, PasswordHasher<string> hasher)
{
    internal IDataProtector ForKey(Guid id) => keys.CreateProtector("CraftOS.Totp.v1", id.ToString());

    internal string Seal(string purpose, FactorState proof) =>
        keys.CreateProtector("CraftOS.Enrollment.v1", purpose).Protect(JsonSerializer.Serialize(proof));

    internal FactorState Open(string purpose, string? value, Guid? user = null, Guid? session = null)
    {
        if (value is not { Length: > 0 and <= 65536 }) throw new AccountException(AccountError.Unauthorized);
        try
        {
            var json = keys.CreateProtector("CraftOS.Enrollment.v1", purpose).Unprotect(value);
            var proof = JsonSerializer.Deserialize<FactorState>(json);
            if (proof is null || proof.User != user || proof.Session != session || proof.ExpiresAt <= DateTime.UtcNow)
                throw new AccountException(AccountError.Unauthorized);
            return proof;
        }
        catch (Exception e) when (e is CryptographicException or JsonException or FormatException)
        {
            throw new AccountException(AccountError.Unauthorized);
        }
    }

    internal async Task Consume(Guid user, FactorState proof, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (proof.ExpiresAt <= now || await db.Set<FactorUse>().AnyAsync(u => u.Id == proof.Id, ct))
            throw new AccountException(AccountError.Unauthorized);
        await db.Set<FactorUse>().Where(u => u.UserId == user && u.ExpiresAt <= now).ExecuteDeleteAsync(ct);
        db.Add(new FactorUse(proof.Id, user, proof.ExpiresAt));
    }

    internal async Task Password(UserAccount user, string? password, CancellationToken ct)
    {
        if (password is not { Length: > 0 and <= 512 }) throw new AccountException(AccountError.Unauthorized);
        var key = await db.Set<LoginKey>().SingleOrDefaultAsync(k => k.UserId == user.Id, ct);
        if (key?.PasswordHash is not string hash || hasher.VerifyHashedPassword(user.Handle, hash, password.Normalize()) ==
            PasswordVerificationResult.Failed) throw new AccountException(AccountError.Unauthorized);
    }

    internal static long Verify(byte[] key, string? code)
    {
        if (code is not { Length: 6 } || !code.All(char.IsAsciiDigit)
            || !new Totp(key).VerifyTotp(code, out var step, new VerificationWindow(1, 0)))
            throw new AccountException(AccountError.Unauthorized);
        return step;
    }

    internal async Task RequireTotp(Guid user, string? code, CancellationToken ct)
    {
        var factor = await db.Set<SecondFactor>().SingleOrDefaultAsync(f => f.UserId == user, ct);
        if (factor is null) return;
        byte[] key;
        try { key = ForKey(user).Unprotect(factor.ProtectedKey); }
        catch (CryptographicException) { throw new AccountException(AccountError.Unauthorized); }
        try
        {
            var step = Verify(key, code);
            if (step <= factor.LastStep) throw new AccountException(AccountError.Unauthorized);
            db.Entry(factor).Property(f => f.LastStep).CurrentValue = step;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}

public sealed partial class FactorService(IdentityDbContext db, ILoginActor actor, FactorProof proof, PasskeySite site) : IFactors
{
    public Task<FactorView> Read(CancellationToken ct) => WithSession(async account =>
    {
        var enabled = await db.Set<SecondFactor>().AnyAsync(f => f.UserId == account.Id, ct);
        var list = await db.Set<Passkey>().Where(p => p.UserId == account.Id).OrderBy(p => p.CreatedAt)
            .Select(p => new PasskeyView(p.Id, p.Label, p.CreatedAt)).ToArrayAsync(ct);
        return new FactorView(enabled, site.Enabled, list);
    }, ct);

    public Task<TotpSetup> StartTotp(string? password, CancellationToken ct) => WithSession(async account =>
    {
        await proof.Password(account, password, ct);
        if (await db.Set<SecondFactor>().AnyAsync(f => f.UserId == account.Id, ct)) throw new AccountException(AccountError.Conflict);
        var key = Base32Encoding.ToString(RandomNumberGenerator.GetBytes(20));
        var state = new FactorState(Guid.NewGuid(), account.Id, actor.AccessId, key, AccessKeys.IssuedAt().AddMinutes(5));
        return new TotpSetup(key, proof.Seal("totp", state), state.ExpiresAt);
    }, ct);

    public Task<Recovery> EnableTotp(string? state, string? code, CancellationToken ct) => WithSession(async account =>
    {
        var setup = proof.Open("totp", state, account.Id, actor.AccessId);
        if (await db.Set<SecondFactor>().AnyAsync(f => f.UserId == account.Id, ct)) throw new AccountException(AccountError.Conflict);
        var key = Base32Encoding.ToBytes(setup.Payload);
        var recovery = AccessKeys.Create("rc_");
        try
        {
            var step = FactorProof.Verify(key, code);
            await proof.Consume(account.Id, setup, ct);
            db.Add(new SecondFactor(account.Id, proof.ForKey(account.Id).Protect(key), AccessKeys.Digest(recovery), step));
        }
        finally { CryptographicOperations.ZeroMemory(key); }
        await Retire(account.Id, actor.AccessId, ct);
        db.Record(account.Id, account.Id, null, "totp.enabled");
        await db.SaveChangesAsync(ct);
        return new Recovery(recovery);
    }, ct);

    public Task DisableTotp(string? password, string? code, CancellationToken ct) => WithSession(async account =>
    {
        await proof.Password(account, password, ct);
        await proof.RequireTotp(account.Id, code, ct);
        var factor = await db.Set<SecondFactor>().SingleOrDefaultAsync(f => f.UserId == account.Id, ct)
            ?? throw new AccountException(AccountError.Conflict);
        db.Remove(factor);
        await Retire(account.Id, actor.AccessId, ct);
        db.Record(account.Id, account.Id, null, "totp.disabled");
        await db.SaveChangesAsync(ct);
        return true;
    }, ct);

    public Task Recover(string? handle, string? password, string? recoveryCode, CancellationToken ct)
    {
        var name = handle?.Trim().ToLowerInvariant();
        if (name is not { Length: >= 3 and <= 48 } || name.Any(char.IsControl) || !AccessKeys.Matches(recoveryCode, "rc_"))
            throw new AccountException(AccountError.Unauthorized);
        return db.Lookup(name, async () =>
        {
            var id = await db.Set<UserAccount>().Where(a => a.Handle == name && a.Enabled).Select(a => a.Id).SingleOrDefaultAsync(ct);
            if (id == Guid.Empty) throw new AccountException(AccountError.Unauthorized);
            await db.SelectActor(id, ct);
            var account = await db.LockAccount(id, ct);
            await proof.Password(account, password, ct);
            var factor = await db.Set<SecondFactor>().SingleOrDefaultAsync(f => f.UserId == id, ct);
            if (factor is null || !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(factor.RecoveryDigest),
                Convert.FromHexString(AccessKeys.Digest(recoveryCode!)))) throw new AccountException(AccountError.Unauthorized);
            db.Remove(factor);
            await db.Set<Passkey>().Where(p => p.UserId == id).ExecuteDeleteAsync(ct);
            await Retire(id, null, ct);
            db.Record(id, id, null, "factors.recovered");
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
    }

    private Task Retire(Guid user, Guid? except, CancellationToken ct) =>
        db.Set<AccessGrant>().Where(g => g.UserId == user && g.Id != except && g.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(g => g.RevokedAt, DateTime.UtcNow), ct);

    private Task<T> WithSession<T>(Func<UserAccount, Task<T>> action, CancellationToken ct)
    {
        if (actor.Kind != AccessKind.Session) throw new AccountException(AccountError.Forbidden);
        return db.Run(actor.UserId, false, async () =>
        {
            var account = await db.LockAccount(actor.UserId, ct);
            var now = DateTime.UtcNow;
            if (!await db.Set<AccessGrant>().AnyAsync(g => g.Id == actor.AccessId && g.UserId == account.Id
                && g.TenantId == null && g.Digest == actor.AccessDigest && g.RevokedAt == null && g.ExpiresAt > now
                && g.AbsoluteEnd > now, ct)) throw new AccountException(AccountError.Unauthorized);
            return await action(account);
        }, ct);
    }
}
