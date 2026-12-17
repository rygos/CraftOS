using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Identity.Contracts.V1;
using Microsoft.AspNetCore.WebUtilities;
using Novell.Directory.Ldap;

namespace CraftOS.Identity;

public sealed partial class ExternalSignIn(IdentityDbContext db, ExternalProviders settings, FactorProof proof,
    IHttpClientFactory clients) : IExternalSignIn
{
    private sealed record Flow(string Nonce, string Verifier);
    private sealed record Pending(string ProviderId, Guid UserId, string Subject, string Configuration);
    private static AccountException Rejected() => new(AccountError.Unauthorized);
    private static string RandomValue() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    private string Callback(Provider provider) => settings.Origin + "/api/v1/auth/sso/return/" + provider.Id;
    private static string Fingerprint(Provider provider) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(provider)));
    private static string RequestPurpose(Provider provider) => "sso.request:" + Fingerprint(provider);

    public ExternalOption[] List() => settings.Providers.Select(p => new ExternalOption(p.Id, p.Name, p.Kind)).ToArray();

    public SignInRedirect Start(string? id, string origin)
    {
        var provider = settings.Find(id);
        if (!provider.Interactive || origin != settings.Origin) throw Rejected();
        var flow = new Flow(RandomValue(), RandomValue());
        var state = new FactorState(Guid.NewGuid(), null, null, JsonSerializer.Serialize(flow), AccessKeys.IssuedAt().AddMinutes(5));
        var relay = state.Id.ToString("N");
        var target = provider.Kind == "oidc" ? OpenIdStart(provider, flow, relay) : SamlStart(provider, relay);
        return new(target, proof.Seal(RequestPurpose(provider), state));
    }

    public async Task<ExternalConfirmation> Confirm(string id, bool saml, string origin, string? correlation, string? state,
        string? value, string? issuer, CancellationToken ct)
    {
        var provider = settings.Find(id);
        if (!provider.Interactive || saml != (provider.Kind == "saml") || origin != provider.Endpoint!.GetLeftPart(UriPartial.Authority)
            || string.IsNullOrEmpty(value) || issuer is not null && issuer != provider.Issuer) throw Rejected();
        var request = proof.Open(RequestPurpose(provider), correlation);
        if (state != request.Id.ToString("N")) throw Rejected();
        var flow = JsonSerializer.Deserialize<Flow>(request.Payload) ?? throw Rejected();
        var subject = provider.Kind == "oidc"
            ? await OpenIdSubject(provider, flow, value, ct)
            : SamlSubject(provider, state, value);
        var account = provider.Accounts.SingleOrDefault(a => a.Subject == subject) ?? throw Rejected();
        var now = AccessKeys.IssuedAt();
        await db.Run(account.UserId, false, async () =>
        {
            var owner = await db.LockAccount(account.UserId, ct);
            if (owner.Handle.StartsWith("dev-", StringComparison.Ordinal)) throw Rejected();
            await proof.Consume(account.UserId, request, ct);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        var pending = new Pending(provider.Id, account.UserId, subject, Fingerprint(provider));
        var ticket = request with { Id = Guid.NewGuid(), Payload = JsonSerializer.Serialize(pending), ExpiresAt = now.AddMinutes(2) };
        return new(settings.Origin + "/mandanten#sso", proof.Seal("sso.ticket:" + settings.Origin, ticket));
    }

    public Task<SignedIn> Finish(string? ticket, string origin, string? device, string? code, CancellationToken ct)
    {
        if (origin != settings.Origin) throw Rejected();
        var request = proof.Open("sso.ticket:" + settings.Origin, ticket);
        var pending = JsonSerializer.Deserialize<Pending>(request.Payload) ?? throw Rejected();
        var provider = settings.Find(pending.ProviderId);
        if (!provider.Interactive || pending.Configuration != Fingerprint(provider)
            || !provider.Accounts.Any(a => a.UserId == pending.UserId && a.Subject == pending.Subject)) throw Rejected();
        return Create(pending.UserId, provider.Kind, request, device, code, ct);
    }

    public async Task<SignedIn> Directory(string? id, string? login, string? password, string? device, string? code, CancellationToken ct)
    {
        var provider = settings.Find(id);
        if (provider.Interactive || password is not { Length: > 0 and <= 512 } || password.Contains('\0')
            || login is not { Length: > 0 and <= 80 }) throw Rejected();
        var mapping = provider.Accounts.SingleOrDefault(a => string.Equals(a.Login, login, StringComparison.OrdinalIgnoreCase))
            ?? throw Rejected();
        await DirectoryProof(provider, mapping, password, ct);
        return await Create(mapping.UserId, provider.Kind, null, device, code, ct);
    }

    private static async Task DirectoryProof(Provider provider, ExternalAccount mapping, string password, CancellationToken ct)
    {
        var ad = provider.Kind == "ad";
        var id = ad ? "objectGUID" : "entryUUID";
        var active = ad ? "userAccountControl" : provider.ActiveAttribute!;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            var tls = new LdapConnectionOptions().UseSsl().ConfigureSslProtocols(
                System.Security.Authentication.SslProtocols.Tls12 | System.Security.Authentication.SslProtocols.Tls13)
                .ConfigureRemoteCertificateValidationCallback((_, cert, _, errors) =>
                    cert is not null && errors == System.Net.Security.SslPolicyErrors.None);
            using var ldap = new LdapConnection(tls) { ConnectionTimeout = 5000 };
            ldap.Constraints = new LdapConstraints { ReferralFollowing = false, TimeLimit = 5000 };
            await ldap.ConnectAsync(provider.Endpoint!.IdnHost, provider.Endpoint.Port, limit.Token);
            await ldap.BindAsync(mapping.Dn!, password, limit.Token);
            if (!ldap.Bound) throw Rejected();
            var entry = await ldap.ReadAsync(mapping.Dn!, [id, active], limit.Token);
            if (entry is null || !entry.TryGet(id, out var identity) || !entry.TryGet(active, out var status)
                || identity is null || status is null
                || identity.Size() != 1 || status.Size() != 1) throw Rejected();
            var expected = Guid.Parse(mapping.Subject);
            if (ad)
            {
                if (identity.ByteValue.Length != 16 || new Guid(identity.ByteValue) != expected
                    || !uint.TryParse(status.StringValue, out var flags) || (flags & 2) != 0) throw Rejected();
            }
            else if (!Guid.TryParseExact(identity.StringValue, "D", out var actual) || actual != expected
                || status.StringValue != provider.ActiveValue) throw Rejected();
        }
        catch (Exception e) when (e is LdapException or IOException or System.Net.Sockets.SocketException
            or System.Security.Authentication.AuthenticationException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw Rejected();
        }
    }

    private Task<SignedIn> Create(Guid id, string kind, FactorState? ticket, string? device, string? code, CancellationToken ct)
    {
        var label = AccessKeys.Label(device);
        return db.Run(id, false, async () =>
        {
            var account = await db.LockAccount(id, ct);
            if (account.Handle.StartsWith("dev-", StringComparison.Ordinal)) throw Rejected();
            await proof.RequireTotp(id, code, ct);
            if (ticket is not null) await proof.Consume(id, ticket, ct);
            db.Record(id, id, null, "external." + kind);
            return await SignInService.CreateSession(db, id, label, ct);
        }, ct);
    }
}
