using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Identity.Contracts.V1;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Identity;

public sealed class PasskeySite
{
    private readonly string? origin;
    private readonly Fido2? verifier;
    internal bool Enabled => verifier is not null;

    public PasskeySite(string? configured, bool development)
    {
        if (string.IsNullOrEmpty(configured)) return;
        if (!Uri.TryCreate(configured, UriKind.Absolute, out var uri)
            || uri.HostNameType != UriHostNameType.Dns || uri.UserInfo != "" || uri.Host.EndsWith('.')
            || configured != uri.GetLeftPart(UriPartial.Authority)
            || (uri.Scheme != "https" && !(development && uri.Scheme == "http" && uri.Host == "localhost")))
            throw new InvalidOperationException("CRAFTOS_PASSKEY_ORIGIN requires a canonical HTTPS origin with a DNS name.");
        origin = configured;
        verifier = new Fido2(new Fido2Configuration
        {
            RPID = uri.IdnHost, RPName = "CraftOS", Origins = new HashSet<string> { origin },
            ChallengeSize = 32, Timeout = 120000, AllowCrossOriginRequests = false
        });
    }

    internal Fido2 For(string requestOrigin) => verifier is not null && requestOrigin == origin
        ? verifier : throw new AccountException(AccountError.Forbidden);
}

public sealed partial class FactorService
{
    private const int PasskeyLimit = 10;
    private static string Lookup(byte[] id) => Convert.ToHexString(SHA256.HashData(id));
    private static AccountException Rejected() => new(AccountError.Unauthorized);

    private PasskeyOptions Begin(string purpose, string json, Guid? user = null, Guid? session = null)
    {
        var state = new FactorState(Guid.NewGuid(), user, session, json, AccessKeys.IssuedAt().AddMinutes(2));
        return new PasskeyOptions(JsonSerializer.Deserialize<JsonElement>(json), proof.Seal(purpose, state), state.ExpiresAt);
    }

    public Task<PasskeyOptions> StartRegistration(string origin, CancellationToken ct) => WithSession(async account =>
    {
        var verifier = site.For(origin);
        var prior = await db.Set<Passkey>().Where(p => p.UserId == account.Id).OrderBy(p => p.CreatedAt).ToArrayAsync(ct);
        if (prior.Length >= PasskeyLimit) throw new AccountException(AccountError.Conflict);
        var options = verifier.RequestNewCredential(new RequestNewCredentialParams
        {
            User = new Fido2User
            {
                Name = account.Handle, DisplayName = account.DisplayName,
                Id = prior.FirstOrDefault()?.UserHandle ?? RandomNumberGenerator.GetBytes(32)
            },
            AuthenticatorSelection = new AuthenticatorSelection
            {
                ResidentKey = ResidentKeyRequirement.Required, UserVerification = UserVerificationRequirement.Required
            },
            AttestationPreference = AttestationConveyancePreference.None,
            ExcludeCredentials = prior.Select(p => new PublicKeyCredentialDescriptor(p.CredentialId)).ToArray()
        });
        return Begin("create:" + origin, options.ToJson(), account.Id, actor.AccessId);
    }, ct);

    private static T ReadCredential<T>(JsonElement credential) where T : class
    {
        if (credential.ValueKind != JsonValueKind.Object || credential.GetRawText().Length > 131072) throw Rejected();
        try { return credential.Deserialize<T>(JsonSerializerOptions.Web) ?? throw Rejected(); }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException) { throw Rejected(); }
    }

    // Only the library call handles untrusted WebAuthn bytes. Keep database and service failures outside this boundary.
    private static async Task<T> VerifyCredential<T>(Func<Task<T>> verify)
    {
        try { return await verify(); }
        catch (Exception e) when (e is Fido2VerificationException or JsonException or CryptographicException or FormatException
            or ArgumentException or InvalidOperationException or IndexOutOfRangeException or OverflowException
            or System.Formats.Cbor.CborContentException or EndOfStreamException or NotSupportedException)
        {
            throw Rejected();
        }
    }

    public Task Register(string origin, string? state, JsonElement credential, string? label,
        string? password, string? code, CancellationToken ct) => WithSession(async account =>
    {
        var verifier = site.For(origin);
        var setup = proof.Open("create:" + origin, state, account.Id, actor.AccessId);
        var name = AccessKeys.Label(label);
        await proof.Password(account, password, ct);
        await proof.RequireTotp(account.Id, code, ct);
        var prior = await db.Set<Passkey>().Where(p => p.UserId == account.Id).ToArrayAsync(ct);
        var options = CredentialCreateOptions.FromJson(setup.Payload);
        if (prior.Length >= PasskeyLimit || prior.Any(p => !p.UserHandle.SequenceEqual(options.User.Id)))
            throw new AccountException(AccountError.Conflict);
        var raw = ReadCredential<AuthenticatorAttestationRawResponse>(credential);
        if (raw.RawId is not { Length: > 0 and <= 1023 } || raw.Response?.AttestationObject is not { Length: > 0 }
            || raw.Response.ClientDataJson is not { Length: > 0 }) throw Rejected();
        var result = await VerifyCredential(() => verifier.MakeNewCredentialAsync(new MakeNewCredentialParams
        {
            AttestationResponse = raw, OriginalOptions = options,
            IsCredentialIdUniqueToUserCallback = (args, _) =>
                Task.FromResult(prior.All(p => !p.CredentialId.SequenceEqual(args.CredentialId)))
        }, ct));
        if (!raw.RawId.SequenceEqual(result.Id)) throw Rejected();
        await proof.Consume(account.Id, setup, ct);
        db.Add(new Passkey(Guid.CreateVersion7(), account.Id, name, result.Id, Lookup(result.Id),
            result.User.Id, result.PublicKey, result.SignCount, AccessKeys.IssuedAt()));
        db.Record(account.Id, account.Id, null, "passkey.registered");
        await db.SaveChangesAsync(ct);
        return true;
    }, ct);

    public Task RemovePasskey(Guid id, string? password, string? code, CancellationToken ct) => WithSession(async account =>
    {
        await proof.Password(account, password, ct);
        await proof.RequireTotp(account.Id, code, ct);
        var key = await db.Set<Passkey>().SingleOrDefaultAsync(p => p.UserId == account.Id && p.Id == id, ct)
            ?? throw new AccountException(AccountError.NotFound);
        db.Remove(key);
        await Retire(account.Id, actor.AccessId, ct);
        db.Record(account.Id, account.Id, null, "passkey.removed");
        await db.SaveChangesAsync(ct);
        return true;
    }, ct);

    public PasskeyOptions StartAssertion(string origin)
    {
        var options = site.For(origin).GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = [], UserVerification = UserVerificationRequirement.Required
        });
        return Begin("get:" + origin, options.ToJson());
    }

    public Task<SignedIn> Authenticate(string origin, string? state, JsonElement credential, string? device, string? code,
        CancellationToken ct)
    {
        var verifier = site.For(origin);
        var challenge = proof.Open("get:" + origin, state);
        var label = AccessKeys.Label(device);
        var raw = ReadCredential<AuthenticatorAssertionRawResponse>(credential);
        if (raw.RawId is not { Length: > 0 and <= 1023 } || raw.Response?.UserHandle is not { Length: 32 }
            || raw.Response.Signature is not { Length: > 0 } || raw.Response.AuthenticatorData is not { Length: >= 37 }
            || raw.Response.ClientDataJson is not { Length: > 0 }) throw Rejected();
        var lookup = Lookup(raw.RawId);
        return db.Lookup(lookup, async () =>
        {
            var id = await db.Set<Passkey>().Where(p => p.Lookup == lookup).Select(p => p.UserId).SingleOrDefaultAsync(ct);
            if (id == Guid.Empty) throw Rejected();
            await db.SelectActor(id, ct);
            await db.LockAccount(id, ct);
            var key = await db.Set<Passkey>().SingleOrDefaultAsync(p => p.UserId == id && p.Lookup == lookup, ct);
            if (key is null || !key.CredentialId.SequenceEqual(raw.RawId) || !key.UserHandle.SequenceEqual(raw.Response.UserHandle))
                throw Rejected();
            var verified = await VerifyCredential(() => verifier.MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse = raw, OriginalOptions = AssertionOptions.FromJson(challenge.Payload),
                StoredPublicKey = key.PublicKey, StoredSignatureCounter = checked((uint)key.Counter),
                IsUserHandleOwnerOfCredentialIdCallback = (args, _) =>
                    Task.FromResult(args.UserHandle.SequenceEqual(key.UserHandle) && args.CredentialId.SequenceEqual(key.CredentialId))
            }, ct));
            await proof.RequireTotp(id, code, ct);
            await proof.Consume(id, challenge, ct);
            db.Entry(key).Property(p => p.Counter).CurrentValue = verified.SignCount;
            db.Record(id, id, null, "passkey.used");
            return await SignInService.CreateSession(db, id, label, ct);
        }, ct);
    }
}
