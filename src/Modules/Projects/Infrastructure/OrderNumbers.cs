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

    private static string Dated(string pattern, DateOnly day)
    {
        var culture = CultureInfo.InvariantCulture;
        return pattern.Replace("{JJJJ}", day.ToString("yyyy", culture))
            .Replace("{JJ}", day.ToString("yy", culture)).Replace("{MM}", day.ToString("MM", culture));
    }

    public static string Format(string pattern, int digits, long next, DateOnly day) =>
        Dated(pattern, day).Replace("{NR}", next.ToString("D" + digits.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture));

    // The validated alphabet contains just one regex metacharacter (period). Only {NR}
    // captures. Year and month cover previous UTC periods without resetting the counter.
    internal static string Expression(string pattern, int digits, DateOnly? day = null)
    {
        if (day.HasValue) pattern = Dated(pattern, day.Value);
        var width = digits.ToString(CultureInfo.InvariantCulture);
        var number = digits == 12 ? "([0-9]{12})" : "([0-9]{" + width + "}|[1-9][0-9]{" + width + ",11})";
        return "^" + Validate(pattern, digits, 1).Replace(".", "[.]")
            .Replace("{JJJJ}", "(?:000[1-9]|00[1-9][0-9]|0[1-9][0-9]{2}|[1-9][0-9]{3})")
            .Replace("{JJ}", "[0-9]{2}").Replace("{MM}", "(?:0[1-9]|1[0-2])")
            .Replace("{NR}", number) + "$";
    }

    internal static string? Manual(string? input)
    {
        if (input is null) return null;
        var number = input.Trim().ToUpperInvariant();
        if (!ValidNumber(number)) throw new CustomerException(CustomerError.Invalid);
        return number;
    }
}

internal sealed record OrderSeries(Guid TenantId, Guid CompanyId, long Revision, string Pattern, int Digits,
    long First, Guid ActorId, DateTime OccurredAt, string Reason, string Mode);
internal sealed record NumberAssignment(Guid TenantId, Guid CompanyId, Guid OrderId, Guid CustomerId,
    long? Sequence, long SeriesRevision, Guid ActorId, Guid? RequestId);

public sealed partial class OrderRegister : IOrderDocuments
{
    private Task<OrderSeries?> CurrentSeries(Guid tenant, Guid company, CancellationToken ct) =>
        db.Set<OrderSeries>().AsNoTracking().Where(s => s.TenantId == tenant && s.CompanyId == company)
            .OrderByDescending(s => s.Revision).FirstOrDefaultAsync(ct);

    private static string OrderMode(OrderSeries? series) =>
        series == null ? "standard" : series.Mode == "manual" ? "manual" : "automatic";

    private Task<long> HighestOrder(Guid tenant, Guid company, string pattern, int digits, CancellationToken ct)
    {
        var expression = OrderNumbers.Expression(pattern, digits);
        return db.Database.SqlQuery<long>($"""
            SELECT coalesce(max(substring(number COLLATE "C" FROM {expression})::bigint), 0) AS "Value"
            FROM projects.customer_order WHERE tenant_id = {tenant} AND company_id = {company}
            """).SingleAsync(ct);
    }

    private async Task<long> IssuedFloor(Guid tenant, Guid company, OrderSeries? series, CancellationToken ct)
    {
        var last = await db.Set<NumberAssignment>().Where(o => o.TenantId == tenant && o.CompanyId == company)
            .MaxAsync(o => o.Sequence, ct) ?? 0;
        var migrated = await db.Set<OrderOrigin>().Where(o => o.TenantId == tenant && o.CompanyId == company)
            .MaxAsync(o => o.Sequence, ct) ?? 0;
        var issued = Math.Min(OrderNumbers.MaxNumber, Math.Max(last, migrated));
        return Math.Max(issued + 1, series?.First ?? 1);
    }

    private async Task<(long Sequence, string? Number)> NextNumber(Guid tenant, Guid company,
        OrderSeries? series, DateTime now, CancellationToken ct)
    {
        var sequence = await IssuedFloor(tenant, company, series, ct);
        var pattern = series?.Pattern ?? "AU-{NR}";
        var digits = series?.Digits ?? 6;
        var day = DateOnly.FromDateTime(now);
        if (series is { Mode: "manual" or "automatic" })
        {
            sequence = Math.Max(sequence, await HighestOrder(tenant, company, pattern, digits, ct) + 1);
            if (series.Mode == "manual") return (sequence, null);
        }
        else if (sequence <= OrderNumbers.MaxNumber)
        {
            // Legacy mixed entry skips exactly the occupied run from the next counter. One
            // query after the indexed lookup handles any length of contiguous historical data.
            var candidate = OrderNumbers.Format(pattern, digits, sequence, day);
            if (await db.Set<RegisteredOrder>().AnyAsync(o => o.TenantId == tenant && o.CompanyId == company &&
                    o.Number == candidate, ct))
            {
                var expression = OrderNumbers.Expression(pattern, digits, day);
                sequence = await db.Database.SqlQuery<long>($"""
                    WITH occupied AS (
                        SELECT substring(number COLLATE "C" FROM {expression})::bigint AS n
                        FROM projects.customer_order WHERE tenant_id = {tenant} AND company_id = {company}
                    ), ranked AS (
                        SELECT n, row_number() OVER (ORDER BY n) AS position FROM occupied WHERE n >= {sequence}
                    )
                    SELECT {sequence} + count(*) FILTER (WHERE n = {sequence} + position - 1) AS "Value" FROM ranked
                    """).SingleAsync(ct);
            }
        }
        return (sequence, sequence <= OrderNumbers.MaxNumber ? OrderNumbers.Format(pattern, digits, sequence, day) : null);
    }

    private async Task<(RegisteredOrder Order, long? Sequence)> Allocate(CustomerScope scope, Guid company,
        Guid customer, string title, Guid? request, string? manual, long? revision, bool fromQuote,
        CancellationToken ct)
    {
        var tenant = scope.TenantId;
        var series = await CurrentSeries(tenant, company, ct);
        if (series != null && !await sources.CustomNumbers(tenant, company, ct))
            throw new CustomerException(CustomerError.Forbidden);
        if (revision.HasValue && revision != (series?.Revision ?? 0)) throw new CustomerException(CustomerError.Conflict);
        if (series?.Mode == "manual" && manual is null) throw new CustomerException(CustomerError.Invalid);
        if (manual != null && (series == null ? fromQuote : series.Mode != "manual"))
            throw new CustomerException(CustomerError.Conflict);

        var now = clock.GetUtcNow().UtcDateTime;
        long? sequence = null;
        var number = manual;
        if (number is null)
        {
            (sequence, number) = await NextNumber(tenant, company, series, now, ct);
            if (number is null) throw new CustomerException(CustomerError.Conflict);
        }
        var row = new RegisteredOrder(tenant, Guid.CreateVersion7(), customer, company, number, title, scope.ActorId, now);
        db.Add(row);
        if (sequence.HasValue || series != null)
            db.Add(new NumberAssignment(tenant, company, row.Id, customer, sequence, series?.Revision ?? 0,
                scope.ActorId, request));
        return (row, sequence);
    }
}
