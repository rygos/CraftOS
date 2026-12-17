using CraftOS.CRM.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.CRM.CustomerRules;

namespace CraftOS.CRM;

internal static class CreditRules
{
    internal static CreditPermission Configure(Guid tenantId, CreditPermission? current, CreditSetup input, bool available)
    {
        if (input.Revision != (current?.Revision ?? 0)) throw new CustomerException(CustomerError.Conflict);
        if (!input.Enabled)
            return new(tenantId, current?.Id ?? Guid.CreateVersion7(), false, "", "", "", "", 0, input.Revision + 1);
        if (!available) throw new CustomerException(CustomerError.Forbidden);
        if (input.Provider != "synthetic-v1" || input.Purpose != "test" || input.RetentionDays is < 1 or > 30 ||
            !Document(input.Approval, "REVIEW-") || !Document(input.Basis, "BASIS-")) throw Invalid();
        return new(tenantId, current?.Id ?? Guid.CreateVersion7(), true, input.Provider, input.Approval!,
            input.Basis!, input.Purpose, input.RetentionDays, input.Revision + 1);
    }

    private static bool Document(string? value, string prefix) =>
        value is { Length: <= 72 } && value.StartsWith(prefix, StringComparison.Ordinal) &&
        value.Length > prefix.Length && value[prefix.Length..].All(char.IsAsciiLetterOrDigit);

    internal static Task<CheckReceipt> Send(ICreditAdapter adapter, CreditPermission? profile, CheckRequest request,
        CancellationToken ct)
    {
        if (!adapter.Available || profile is not { Enabled: true, Provider: "synthetic-v1", Purpose: "test",
            RetentionDays: >= 1 and <= 30 } || !Document(profile.Approval, "REVIEW-") || !Document(profile.Basis, "BASIS-"))
            throw new CustomerException(CustomerError.Forbidden);
        if (request.Revision != profile.Revision) throw new CustomerException(CustomerError.Conflict);
        if (request.Reference is not ("DEMO-OK" or "DEMO-OFFLINE")) throw Invalid();
        return adapter.Send(new TestQuery(request.Reference), ct);
    }
}

public sealed partial class CustomerService : ICreditService
{
    public Task<CreditProfile> ReadProfile(Guid tenantId, CancellationToken ct) =>
        SalesScope(tenantId, null, "credit", false, async scope =>
            Profile(await CreditPolicy(tenantId, ct), scope.Creator), ct);

    public Task<CreditProfile> SetProfile(Guid tenantId, CreditSetup input, CancellationToken ct) =>
        SalesScope(tenantId, null, "credit", true, async scope =>
        {
            var current = await CreditPolicy(tenantId, ct);
            var next = CreditRules.Configure(tenantId, current, input, credit.Available);
            if (current is null) db.Add(next);
            else db.Entry(current).CurrentValues.SetValues(next);
            await Record(scope, next.Id, "credit.configured", ct, next.Revision);
            return Profile(next, true);
        }, ct);

    public Task<CheckReceipt> Check(Guid tenantId, Guid customerId, CheckRequest request, CancellationToken ct) =>
        SalesScope(tenantId, customerId, "credit", false, async scope =>
        {
            var profile = await db.Set<CreditPermission>().FromSql($"""
                SELECT * FROM crm.credit_permission WHERE tenant_id = {tenantId} FOR SHARE
                """).SingleOrDefaultAsync(ct);
            var result = await CreditRules.Send(credit, profile, request, ct);
            await Record(scope, Guid.CreateVersion7(), "credit.checked", ct);
            return result;
        }, ct);

    private Task<CreditPermission?> CreditPolicy(Guid tenantId, CancellationToken ct) =>
        db.Set<CreditPermission>().SingleOrDefaultAsync(c => c.TenantId == tenantId, ct);
    private CreditProfile Profile(CreditPermission? policy, bool creator) =>
        new(policy?.Revision ?? 0, credit.Available, credit.Available && policy?.Enabled == true, creator,
            policy?.Provider, creator ? policy?.Approval : null, creator ? policy?.Basis : null, policy?.Purpose,
            policy?.RetentionDays);
}
