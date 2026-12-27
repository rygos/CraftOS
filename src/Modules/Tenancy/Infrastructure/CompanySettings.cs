using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Tenancy;

public sealed partial class TenantService : ICompanySettings
{
    private static readonly string[] CompanyModules = ["M36", "M28"];

    public Task<CompanySetup> ReadSetup(Guid tenantId, Guid companyId, CancellationToken ct) =>
        InTransaction(async () =>
        {
            var tenant = await Load(tenantId, false, ct);
            await OpenSettings(tenant, companyId, ct);
            return await Settings(tenant, companyId, ct);
        }, ct);

    private async Task<Company> OpenSettings(Tenant tenant, Guid companyId, CancellationToken ct)
    {
        if (actor.TokenMembershipId is not null || tenant.CreatorId != actor.UserId)
            throw new TenantException(Reason.Forbidden);
        var company = await OpenCompany(tenant.Id, companyId, ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_catalog.set_config('craftos.company_admin', 'yes', true)", ct);
        return company;
    }

    private async Task<CompanySetup> Settings(Tenant tenant, Guid companyId, CancellationToken ct)
    {
        var active = await db.Set<CompanyModule>().Where(m => m.TenantId == tenant.Id && m.CompanyId == companyId && m.Enabled)
            .Select(m => m.Code).ToArrayAsync(ct);
        var modules = CompanyModules.Select(m => new ModuleView(m, features.Licensed(tenant.Id, companyId, m),
            active.Contains(m))).ToArray();
        if (!modules.Any(m => m.Code == "M36" && m.Licensed && m.Enabled))
            return new(tenant.Revision, companyId, modules, [], [], []);
        var headers = await db.Set<Letterhead>().Where(h => h.TenantId == tenant.Id && h.CompanyId == companyId)
            .OrderBy(h => h.Id).Select(h => new LetterheadView(h.Id, h.Lines)).ToArrayAsync(ct);
        var series = await SeriesWithEditions(
            db.Set<NumberSeries>().Where(s => s.TenantId == tenant.Id && s.CompanyId == companyId),
            db.Set<NumberEdition>()).ToArrayAsync(ct);
        return new(tenant.Revision, companyId, modules, headers, series, Jurisdictions.Available(features.SyntheticProfiles));
    }

    internal static IQueryable<SeriesView> SeriesWithEditions(IQueryable<NumberSeries> series,
        IQueryable<NumberEdition> editions) =>
        series.OrderBy(s => s.Prefix)
            .SelectMany(s => editions.Where(e => e.TenantId == s.TenantId && e.CompanyId == s.CompanyId
                    && e.SeriesId == s.Id).OrderByDescending(e => e.Revision).Take(1).DefaultIfEmpty(),
                (s, e) => DescribeSeries(s, e));

    private static SeriesView DescribeSeries(NumberSeries s, NumberEdition? e)
    {
        if (e is null) throw new TenantException(Reason.Conflict);
        return new(s.Id, s.Prefix, s.Next, s.LetterheadId, s.Profile, e.Revision,
            e.Mode, e.Separator, e.Digits, e.Next, e.ChangeReason);
    }

    private async Task RequireModule(Guid tenantId, Guid companyId, string code, CancellationToken ct)
    {
        if (!features.Licensed(tenantId, companyId, code) || !await db.Set<CompanyModule>().AnyAsync(m =>
            m.TenantId == tenantId && m.CompanyId == companyId && m.Code == code && m.Enabled, ct))
            throw new TenantException(Reason.Forbidden);
    }

    public Task<CompanySetup> SetModule(Guid tenantId, Guid companyId, long revision, string module, bool enabled,
        CancellationToken ct) => InTransaction(async () =>
    {
        var tenant = await BeginChange(tenantId, revision, Operation.Manage, ct);
        await WriteModule(tenant, companyId, module, enabled, ct);
        await db.SaveChangesAsync(ct);
        return await Settings(tenant, companyId, ct);
    }, ct);

    private async Task WriteModule(Tenant tenant, Guid companyId, string module, bool enabled, CancellationToken ct)
    {
        var tenantId = tenant.Id;
        await OpenSettings(tenant, companyId, ct);
        if (!CompanyModules.Contains(module)) throw new TenantException(Reason.Invalid);
        if (enabled && !features.Licensed(tenantId, companyId, module)) throw new TenantException(Reason.Forbidden);
        var row = await db.Set<CompanyModule>().SingleOrDefaultAsync(m =>
            m.TenantId == tenantId && m.CompanyId == companyId && m.Code == module, ct);
        if ((row?.Enabled ?? false) == enabled) throw new TenantException(Reason.Conflict);
        if (row is null) db.Add(new CompanyModule(tenantId, companyId, module, enabled));
        else db.Entry(row).Property(m => m.Enabled).CurrentValue = enabled;
        Record(tenant, "module." + module + (enabled ? ".enabled" : ".disabled"), null, companyId);
    }

    public Task<CompanySetup> AddLetterhead(Guid tenantId, Guid companyId, long revision, string? lines, CancellationToken ct) =>
        InTransaction(async () =>
        {
            var tenant = await BeginChange(tenantId, revision, Operation.Manage, ct);
            await OpenSettings(tenant, companyId, ct);
            await RequireModule(tenantId, companyId, "M36", ct);
            var value = lines?.Replace("\r\n", "\n");
            if (value is null || value.Any(c => char.IsControl(c) && c != '\n')
                || value.Trim().Length is 0 or > 600 || value.Split('\n').Length > 6)
                throw new TenantException(Reason.Invalid);
            var header = new Letterhead(tenantId, companyId, Guid.CreateVersion7(), value.Trim());
            db.Add(header);
            Record(tenant, "letterhead.created", header.Id, companyId);
            await db.SaveChangesAsync(ct);
            return await Settings(tenant, companyId, ct);
        }, ct);

    public Task<CompanySetup> SaveSeries(Guid tenantId, Guid companyId, long revision, Guid? id, string? prefix,
        long next, Guid letterheadId, string? profile, NumberingChange? numberingChange,
        CancellationToken ct) => InTransaction(async () =>
    {
        var tenant = await BeginChange(tenantId, revision, Operation.Manage, ct);
        await OpenSettings(tenant, companyId, ct);
        await RequireModule(tenantId, companyId, "M36", ct);
        var version = Jurisdictions.Select(features.SyntheticProfiles, profile);
        var normalized = numbering.Prefix(prefix) ?? throw new TenantException(Reason.Invalid);
        var mode = "automatic";
        var separator = "-";
        var digits = 6;
        string? reason = null;
        if (numberingChange is { } change)
        {
            if (change.Mode is not ("automatic" or "manual") || change.Separator is null || change.ConfirmedNext != next)
                throw new TenantException(Reason.Invalid);
            (mode, separator, digits, reason) = (change.Mode, change.Separator, change.Digits, Normalize(change.Reason));
        }
        if (numbering.Format(normalized, next, separator, digits) is null) throw new TenantException(Reason.Invalid);
        if (!await db.Set<Letterhead>().AnyAsync(h => h.TenantId == tenantId && h.CompanyId == companyId
            && h.Id == letterheadId, ct)) throw new TenantException(Reason.NotFound);

        var rows = db.Set<NumberSeries>().Where(s => s.TenantId == tenantId && s.CompanyId == companyId);
        var series = new NumberSeries(tenantId, companyId, id ?? Guid.CreateVersion7(), normalized, next, letterheadId, version.Version);
        if (id is null)
        {
            if (await rows.AnyAsync(s => s.Prefix == normalized, ct)) throw new TenantException(Reason.Conflict);
            db.Add(series);
        }
        else
        {
            var current = await rows.SingleOrDefaultAsync(s => s.Id == id, ct) ?? throw new TenantException(Reason.NotFound);
            if (current.Prefix != normalized || current.Next > next) throw new TenantException(Reason.Conflict);
            // Never let an old client implicitly revert an explicitly configured edition to D6.
            var previous = await CurrentEdition(tenantId, companyId, current.Id, ct);
            if (numberingChange is null && previous.ChangeReason is not null)
                throw new TenantException(Reason.Conflict);
            db.Entry(current).CurrentValues.SetValues(series);
        }
        db.Add(new NumberEdition(tenantId, companyId, series.Id, tenant.Revision, next, letterheadId, version.Version,
            version.Evidence, version.Review, mode, separator, digits, reason));
        Record(tenant, id is null ? "series.created" : "series.updated", series.Id, companyId);
        await db.SaveChangesAsync(ct);
        return await Settings(tenant, companyId, ct);
    }, ct);
}
