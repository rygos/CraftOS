using System.Globalization;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

public static class OrderNumbers
{
    public const long MaxNumber = 999999999999;

    public static string Validate(string? input, int digits, long first)
    {
        if (string.IsNullOrWhiteSpace(input) || input.Length > 40 || digits is < 1 or > 12 ||
            first is < 1 or > MaxNumber) throw new CustomerException(CustomerError.Invalid);
        var pattern = input.Trim().ToUpperInvariant();
        if (pattern.Split("{NR}").Length != 2 || pattern.Split("{JJJJ}").Length > 2 ||
            pattern.Split("{JJ}").Length > 2 || pattern.Split("{MM}").Length > 2 ||
            pattern.Contains("{JJJJ}") && pattern.Contains("{JJ}"))
            throw new CustomerException(CustomerError.Invalid);
        var widest = Format(pattern, digits, MaxNumber, new DateOnly(2000, 12, 31));
        if (!ValidNumber(widest)) throw new CustomerException(CustomerError.Invalid);
        return pattern;
    }

    internal static bool ValidNumber(string value) =>
        value.Length is > 0 and <= 32 && char.IsAsciiLetterOrDigit(value[0]) &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');

    public static string Format(string pattern, int digits, long next, DateOnly day)
    {
        var culture = CultureInfo.InvariantCulture;
        return pattern.Replace("{JJJJ}", day.ToString("yyyy", culture))
            .Replace("{JJ}", day.ToString("yy", culture)).Replace("{MM}", day.ToString("MM", culture))
            .Replace("{NR}", next.ToString("D" + digits.ToString(culture), culture));
    }
}

internal sealed record OrderSeries(Guid TenantId, Guid CompanyId, long Revision, string Pattern,
    int Digits, long First, Guid ActorId, DateTime OccurredAt, string Reason);
internal sealed record NumberAssignment(Guid TenantId, Guid CompanyId, Guid OrderId, Guid CustomerId,
    long Sequence, long SeriesRevision, Guid ActorId, Guid? RequestId);

public sealed partial class OrderRegister : IOrderDocuments
{
    private Task<OrderSeries?> CurrentSeries(Guid tenant, Guid company, CancellationToken ct) =>
        db.Set<OrderSeries>().AsNoTracking().Where(s => s.TenantId == tenant && s.CompanyId == company)
            .OrderByDescending(s => s.Revision).FirstOrDefaultAsync(ct);

    private async Task<(long Sequence, string Number)> NextNumber(Guid tenant, Guid company,
        OrderSeries? series, DateTime now, CancellationToken ct)
    {
        var last = await db.Set<NumberAssignment>().Where(o => o.TenantId == tenant && o.CompanyId == company)
            .MaxAsync(o => (long?)o.Sequence, ct) ?? 0;
        var migrated = await db.Set<OrderOrigin>().Where(o => o.TenantId == tenant && o.CompanyId == company)
            .MaxAsync(o => (long?)o.Sequence, ct) ?? 0;
        var sequence = Math.Max(Math.Max(last, migrated), (series?.First ?? 1) - 1);
        var issued = db.Set<RegisteredOrder>().Where(o => o.TenantId == tenant && o.CompanyId == company);
        while (sequence < OrderNumbers.MaxNumber)
        {
            sequence++;
            var number = OrderNumbers.Format(series?.Pattern ?? "AU-{NR}", series?.Digits ?? 6,
                sequence, DateOnly.FromDateTime(now));
            if (!await issued.AnyAsync(o => o.Number == number, ct)) return (sequence, number);
        }
        throw new CustomerException(CustomerError.Conflict);
    }

    public Task<OrderSeriesView> Series(Guid tenantId, Guid companyId, CancellationToken ct) =>
        Settings(tenantId, companyId, null, ct);

    public Task<OrderSeriesView> Configure(Guid tenantId, Guid companyId, SetOrderSeries input, CancellationToken ct) =>
        Settings(tenantId, companyId, input, ct);

    private async Task<OrderSeriesView> Settings(Guid tenant, Guid company, SetOrderSeries? input, CancellationToken ct)
    {
        var enabled = await sources.CustomNumbers(tenant, company, ct);
        return await access.WithAccess<OrderSeriesView>(tenant, scope =>
        {
            var rights = scope.Rights.Activity;
            if (!rights.ReadOrders || !scope.Companies.Any(c => c.Id == company) ||
                input != null && (!enabled || !rights.ManageOrderNumbers)) throw new CustomerException(CustomerError.Forbidden);
            return Transaction<OrderSeriesView>(scope, input is null ? "read" : "configure", async () =>
            {
                var current = await CurrentSeries(tenant, company, ct);
                var now = clock.GetUtcNow().UtcDateTime;
                if (input != null)
                {
                    if (input.Revision != (current?.Revision ?? 0)) throw new CustomerException(CustomerError.Conflict);
                    var pattern = OrderNumbers.Validate(input.Pattern, input.Digits, input.First);
                    if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 240 ||
                        input.Reason.Any(char.IsControl)) throw new CustomerException(CustomerError.Invalid);
                    var last = await NextNumber(tenant, company, current, now, ct);
                    if (input.First < last.Sequence) throw new CustomerException(CustomerError.Conflict);
                    current = new OrderSeries(tenant, company, checked(input.Revision + 1), pattern, input.Digits,
                        input.First, scope.ActorId, now, input.Reason.Trim());
                    db.Add(current);
                    await db.SaveChangesAsync(ct);
                    await db.Entry(current).ReloadAsync(ct);
                }
                var next = await NextNumber(tenant, company, current, now, ct);
                return new(current?.Revision ?? 0, current?.Pattern ?? "AU-{NR}", current?.Digits ?? 6,
                    current?.First ?? 1, next.Sequence, next.Number, enabled && rights.ManageOrderNumbers, enabled,
                    current?.OccurredAt, rights.ManageOrderNumbers ? current?.ActorId : null,
                    rights.ManageOrderNumbers ? current?.Reason : null);
            }, ct, company);
        }, ct);
    }

    private async Task<(RegisteredOrder Order, long Sequence)> Allocate(CustomerScope scope, Guid company,
        Guid customer, string title, Guid? request, bool enabled, CancellationToken ct)
    {
        var tenant = scope.TenantId;
        var series = await CurrentSeries(tenant, company, ct);
        if (series != null && !enabled) throw new CustomerException(CustomerError.Forbidden);
        var now = clock.GetUtcNow().UtcDateTime;
        var (sequence, number) = await NextNumber(tenant, company, series, now, ct);
        var row = new RegisteredOrder(tenant, Guid.CreateVersion7(), customer, company, number, title, scope.ActorId, now);
        db.Add(row);
        db.Add(new NumberAssignment(tenant, company, row.Id, customer, sequence, series?.Revision ?? 0,
            scope.ActorId, request));
        return (row, sequence);
    }
}
