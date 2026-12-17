using System.Text.Json;

namespace CraftOS.Identity.Contracts.V1;

public sealed record PasskeyView(Guid Id, string Label, DateTime CreatedAt);
public sealed record FactorView(bool TotpEnabled, bool PasskeysAvailable, PasskeyView[] Passkeys);
public sealed record TotpSetup(string Key, string State, DateTime ExpiresAt);
public sealed record Recovery(string Code);
public sealed record PasskeyOptions(JsonElement Options, string State, DateTime ExpiresAt);

public interface IFactors
{
    Task<FactorView> Read(CancellationToken ct);
    Task<TotpSetup> StartTotp(string? password, CancellationToken ct);
    Task<Recovery> EnableTotp(string? state, string? code, CancellationToken ct);
    Task DisableTotp(string? password, string? code, CancellationToken ct);
    Task Recover(string? handle, string? password, string? recoveryCode, CancellationToken ct);
    Task<PasskeyOptions> StartRegistration(string origin, CancellationToken ct);
    Task Register(string origin, string? state, JsonElement credential, string? label,
        string? password, string? code, CancellationToken ct);
    Task RemovePasskey(Guid id, string? password, string? code, CancellationToken ct);
    PasskeyOptions StartAssertion(string origin);
    Task<SignedIn> Authenticate(string origin, string? state, JsonElement credential, string? device, string? code, CancellationToken ct);
}
