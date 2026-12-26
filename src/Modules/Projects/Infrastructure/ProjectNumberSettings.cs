using System.Globalization;
using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Projects;

internal sealed record ProjectEdition(long Revision, string Mode, string Pattern, int Digits, long First);

public sealed partial class OrderRegister
{
    // Called only after Transaction has acquired the tenant/company project lock. Limit this
    // operation to one of the companies already checked by CustomerAccess / WithCustomer.
    private async Task<ProjectEdition?> ProjectEditionFor(Guid tenant, Guid company, string action, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('craftos.project_company', {company.ToString()}, true),
                   set_config('craftos.project_series', {action}, true)
            """, ct);
        return await db.Database.SqlQuery<ProjectEdition>($"""
            SELECT revision AS "Revision", mode AS "Mode", pattern AS "Pattern", digits AS "Digits", first AS "First"
            FROM projects.project_series WHERE tenant_id={tenant} AND company_id={company}
            ORDER BY revision DESC LIMIT 1
            """).SingleOrDefaultAsync(ct);
    }

    private Task<long> ProjectMaximum(Guid tenant, Guid company, string pattern, int digits, CancellationToken ct)
    {
        var expression = OrderNumbers.Expression(pattern, digits);
        return db.Database.SqlQuery<long>($"""
            SELECT coalesce(max(substring(number COLLATE "C" FROM {expression})::bigint), 0) AS "Value"
            FROM projects.project WHERE tenant_id={tenant} AND company_id={company}
            """).SingleAsync(ct);
    }

    // Each edition carries its predecessor's high-water mark in First. Only manual entries
    // require matching the current mask. Every automatic issue already has an immutable sequence.
    private async Task<long> ProjectFloor(Guid tenant, Guid company, ProjectEdition? current, CancellationToken ct)
    {
        if (current == null) return 1;
        var issued = await db.Set<RegisteredProject>().Where(p => p.TenantId == tenant && p.CompanyId == company)
            .MaxAsync(p => p.Sequence, ct) ?? 0;
        if (current.Mode == "manual")
            issued = Math.Max(issued, await ProjectMaximum(tenant, company, current.Pattern, current.Digits, ct));
        return Math.Max(current.First, issued + 1);
    }

    private Task<T> WithProjectSettings<T>(Guid tenant, Guid company, bool change, bool write,
        Func<CustomerScope, ProjectEdition?, bool, DateTime, Task<T>> action, CancellationToken ct) =>
        access.WithAccess(tenant, async scope =>
        {
            var rights = scope.Rights.Activity;
            if (!scope.Companies.Any(c => c.Id == company)) throw Unknown();
            if (!rights.ReadProjects || (change && (!scope.Creator || !rights.EditProjects)))
                throw new CustomerException(CustomerError.Forbidden);
            var enabled = await sources.CustomNumbers(tenant, company, ct);
            if (change && !enabled) throw new CustomerException(CustomerError.Forbidden);
            return await Transaction(scope, "directory", async () =>
            {
                var current = await ProjectEditionFor(tenant, company, write ? "configure" : "read", ct);
                return await action(scope, current, enabled, clock.GetUtcNow().UtcDateTime);
            }, ct, company);
        }, ct);

    private static ProjectSeriesView DescribeProject(ProjectEdition? current, long next, DateTime now, bool enabled,
        bool manager)
    {
        var example = current?.Mode == "automatic" && next <= OrderNumbers.MaxNumber && enabled
            ? OrderNumbers.Format(current.Pattern, current.Digits, next, DateOnly.FromDateTime(now)) : null;
        return new(current?.Revision ?? 0, current?.Mode ?? "manual", current?.Pattern ?? "P-{NR}",
            current?.Digits ?? 6, current?.First ?? 1, next, example, enabled && manager, enabled);
    }

    public Task<ProjectSeriesView> ProjectSettings(Guid tenantId, Guid companyId, CancellationToken ct) =>
        WithProjectSettings(tenantId, companyId, false, false, async (scope, current, enabled, now) =>
            DescribeProject(current, await ProjectFloor(tenantId, companyId, current, ct), now, enabled,
                scope.Creator && scope.Rights.Activity.EditProjects), ct);

    private async Task<(SeriesDraft Draft, SeriesPreview Preview)> ProjectPreview(CustomerScope scope, Guid company,
        ProjectEdition? current, SetProjectSeries input, DateTime now, CancellationToken ct)
    {
        // Only validation and presentation are shared with order numbers. No order row participates.
        var draft = SeriesDraft.Read(new(input.Revision, input.Pattern, input.Digits, input.First, input.Reason,
            input.Mode), current?.Revision ?? 0);
        var tenant = scope.TenantId;
        var minimum = await ProjectFloor(tenant, company, current, ct);
        if (current == null || draft.Pattern != current.Pattern || draft.Digits != current.Digits)
            minimum = Math.Max(minimum, await ProjectMaximum(tenant, company, draft.Pattern, draft.Digits, ct) + 1);
        var occupied = await db.Set<RegisteredProject>().LongCountAsync(p =>
            p.TenantId == tenant && p.CompanyId == company, ct);
        var period = now.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        return (draft, NumberPreview("project/" + period, scope, company, draft, minimum, occupied, now));
    }

    public Task<SeriesPreview> PreviewProjectSeries(Guid tenantId, Guid companyId, SetProjectSeries input, CancellationToken ct) =>
        WithProjectSettings(tenantId, companyId, true, false, async (scope, current, _, now) =>
            (await ProjectPreview(scope, companyId, current, input, now, ct)).Preview, ct);

    public Task<ProjectSeriesView> ConfigureProjectSeries(Guid tenantId, Guid companyId, SetProjectSeries input,
        CancellationToken ct) =>
        WithProjectSettings(tenantId, companyId, true, true, async (scope, current, _, now) =>
        {
            if (!input.Confirmed || input.Preview is not { Length: 64 }) throw new CustomerException(CustomerError.Invalid);
            var (draft, preview) = await ProjectPreview(scope, companyId, current, input, now, ct);
            if (!preview.CanApply || preview.Digest != input.Preview) throw new CustomerException(CustomerError.Conflict);
            var revision = draft.Revision + 1;
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO projects.project_series (tenant_id,company_id,revision,mode,pattern,digits,first,reason)
                VALUES ({tenantId},{companyId},{revision},{draft.Mode},{draft.Pattern},{draft.Digits},{draft.First},{draft.Reason})
                """, ct);
            return DescribeProject(new(revision, draft.Mode, draft.Pattern, draft.Digits, draft.First),
                draft.First, now, true, true);
        }, ct);
}
