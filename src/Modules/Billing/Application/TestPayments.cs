using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Billing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing;

// Only the two local providers can sign replies. Their process-local keys are never sent to the browser.
public sealed class TestPayments(bool enabled)
{
    private readonly byte[] onlineKey = RandomNumberGenerator.GetBytes(32);
    private readonly byte[] tillKey = RandomNumberGenerator.GetBytes(32);
    public bool Enabled => enabled;

    private byte[] Tag(Guid tenant, Guid company, Guid invoice, ProviderNotice reply)
    {
        if (!Enabled) throw Forbidden();
        var key = reply.Channel switch { "online" => onlineKey, "till" => tillKey, _ => throw Invalid() };
        return HMACSHA256.HashData(key, JsonSerializer.SerializeToUtf8Bytes(
            new { Version = 1, tenant, company, invoice, Reply = reply with { Signature = "" } }));
    }

    public ProviderNotice Issue(Guid tenant, Guid company, Guid invoice, PaymentView state, TestPaymentReply input)
    {
        if (!Enabled) throw Forbidden();
        if (!input.Confirmed || input.Status is not ("pending" or "declined" or "confirmed")) throw Invalid();
        if (!state.Active || state.Intent is not { } intent || intent.Id != input.IntentId) throw Conflict();
        var reply = new ProviderNotice(intent.Id, intent.Channel!, state.InvoiceNumber,
            "TEST-" + intent.Id.ToString("N").ToUpperInvariant(), input.Status, intent.Amount!, "EUR", state.Today, "");
        return reply with { Signature = Convert.ToHexString(Tag(tenant, company, invoice, reply)) };
    }

    public void Verify(Guid tenant, Guid company, Guid invoice, ProviderNotice reply)
    {
        if (!Enabled || reply.Signature is not { Length: 64 } signature || !signature.All(char.IsAsciiHexDigit) ||
            !CryptographicOperations.FixedTimeEquals(Tag(tenant, company, invoice, reply), Convert.FromHexString(signature)))
            throw Forbidden();
    }
}
