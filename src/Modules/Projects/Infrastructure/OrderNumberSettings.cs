using System.Text.Json;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

internal sealed record SeriesDraft(long Revision, string Mode, string Pattern, int Digits, long First, string Reason)
{
    internal static SeriesDraft Read(SetOrderSeries input, long revision, bool allowLegacy = false)
    {
        if (input.Revision != revision || revision == long.MaxValue) throw new CustomerException(CustomerError.Conflict);
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 240 || input.Reason.Any(char.IsControl) ||
            input.Mode is not ("manual" or "automatic") && !(allowLegacy && input.Mode == null))
            throw new CustomerException(CustomerError.Invalid);
        // An exhausted automatic series can still switch to manual. The sentinel is never issued.
        var exhausted = input.Mode == "manual" && input.First == OrderNumbers.MaxNumber + 1;
        var pattern = OrderNumbers.Validate(input.Pattern, input.Digits, exhausted ? 1 : input.First);
        return new(revision, input.Mode ?? "legacy", pattern, input.Digits, input.First, input.Reason.Trim());
    }
}

public sealed partial class OrderRegister
{
    private static SeriesPreview NumberPreview(string kind, CustomerScope scope, Guid company, SeriesDraft draft,
        long minimum, long occupied, DateTime now)
    {
        var next = Math.Max(minimum, draft.First);
        var example = draft.Mode == "manual" || next > OrderNumbers.MaxNumber ? null :
            OrderNumbers.Format(draft.Pattern, draft.Digits, next, DateOnly.FromDateTime(now));
        var allowed = draft.First >= minimum && (next <= OrderNumbers.MaxNumber ||
            draft.Mode == "manual" && minimum == OrderNumbers.MaxNumber + 1);
        var digest = Fingerprint(JsonSerializer.Serialize(new
        {
            kind, scope.TenantId, company, scope.ActorId, scope.MembershipId, draft, minimum, occupied, example
        }));
        return new(minimum, next, example, allowed, digest);
    }

    private static void ConfirmPreview(SetOrderSeries input, SeriesPreview preview)
    {
        if (!input.Confirmed || input.Preview is not { Length: 64 }) throw new CustomerException(CustomerError.Invalid);
        if (!preview.CanApply || preview.Digest != input.Preview) throw new CustomerException(CustomerError.Conflict);
    }

    private async Task<T> WithOrderSettings<T>(Guid tenant, Guid company, bool configure, bool preview,
        Func<CustomerScope, OrderSeries?, bool, DateTime, Task<T>> action, CancellationToken ct)
    {
        return await access.WithAccess<T>(tenant, async scope =>
        {
            var rights = scope.Rights.Activity;
            if (!scope.Companies.Any(c => c.Id == company)) throw new CustomerException(CustomerError.NotFound);
            if (!rights.ReadOrders || (configure || preview) && !rights.ManageOrderNumbers)
                throw new CustomerException(CustomerError.Forbidden);
            var enabled = await sources.CustomNumbers(tenant, company, ct);
            if ((configure || preview) && !enabled) throw new CustomerException(CustomerError.Forbidden);
            return await Transaction(scope, configure ? "configure" : "read", async () =>
                await action(scope, await CurrentSeries(tenant, company, ct), enabled, clock.GetUtcNow().UtcDateTime),
                ct, company);
        }, ct);
    }

    private async Task<SeriesPreview> OrderPreview(CustomerScope scope, Guid company, OrderSeries? current,
        SeriesDraft draft, DateTime now, CancellationToken ct)
    {
        var tenant = scope.TenantId;
        var minimum = await IssuedFloor(tenant, company, current, ct);
        // Include the last manual/imported values under both masks, also on first opt-in.
        var oldPattern = current?.Pattern ?? "AU-{NR}";
        var oldDigits = current?.Digits ?? 6;
        minimum = Math.Max(minimum, await HighestOrder(tenant, company, oldPattern, oldDigits, ct) + 1);
        if (draft.Pattern != oldPattern || draft.Digits != oldDigits)
            minimum = Math.Max(minimum, await HighestOrder(tenant, company, draft.Pattern, draft.Digits, ct) + 1);
        var count = await db.Set<RegisteredOrder>().LongCountAsync(o =>
            o.TenantId == tenant && o.CompanyId == company, ct);
        return NumberPreview("order", scope, company, draft, minimum, count, now);
    }

    private async Task<OrderSeriesView> OrderSettings(CustomerScope scope, Guid company, OrderSeries? current,
        bool enabled, DateTime now, CancellationToken ct)
    {
        var (next, example) = await NextNumber(scope.TenantId, company, current, now, ct);
        var manager = scope.Rights.Activity.ManageOrderNumbers;
        return new(current?.Revision ?? 0, current?.Pattern ?? "AU-{NR}", current?.Digits ?? 6,
            current?.First ?? 1, next, example, enabled && manager, enabled,
            current?.OccurredAt, manager ? current?.ActorId : null, manager ? current?.Reason : null, OrderMode(current));
    }

    public Task<OrderSeriesView> Series(Guid tenantId, Guid companyId, CancellationToken ct) =>
        WithOrderSettings(tenantId, companyId, false, false, (scope, current, enabled, now) =>
            OrderSettings(scope, companyId, current, enabled, now, ct), ct);

    public Task<SeriesPreview> Preview(Guid tenantId, Guid companyId, SetOrderSeries input, CancellationToken ct) =>
        WithOrderSettings(tenantId, companyId, false, true, (scope, current, _, now) =>
            OrderPreview(scope, companyId, current, SeriesDraft.Read(input, current?.Revision ?? 0), now, ct), ct);

    public Task<OrderSeriesView> Configure(Guid tenantId, Guid companyId, SetOrderSeries input, CancellationToken ct) =>
        WithOrderSettings(tenantId, companyId, true, false, async (scope, current, enabled, now) =>
        {
            // Existing automatic clients may keep their original contract until explicit opt-in.
            var legacy = input.Mode == null && input.Preview == null && !input.Confirmed &&
                (current == null || current.Mode == "legacy");
            var draft = SeriesDraft.Read(input, current?.Revision ?? 0, legacy);
            var preview = await OrderPreview(scope, companyId, current, draft, now, ct);
            if (!legacy) ConfirmPreview(input, preview);
            else if (!preview.CanApply) throw new CustomerException(CustomerError.Conflict);
            var added = new OrderSeries(tenantId, companyId, draft.Revision + 1, draft.Pattern, draft.Digits,
                draft.First, scope.ActorId, now, draft.Reason, draft.Mode);
            db.Add(added);
            await db.SaveChangesAsync(ct);
            await db.Entry(added).ReloadAsync(ct);
            return await OrderSettings(scope, companyId, added, enabled, now, ct);
        }, ct);
}
