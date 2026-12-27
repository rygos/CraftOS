using System.Globalization;
using System.Text.Json;
using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Tenancy;

public sealed partial class TenantService
{
    private static ConfiguredDocument DecodeDocument(string snapshot) =>
        JsonSerializer.Deserialize<ConfiguredDocument>(snapshot) ?? throw new TenantException(Reason.Conflict);

    private async Task<NumberEdition> CurrentEdition(Guid tenantId, Guid companyId, Guid seriesId, CancellationToken ct) =>
        await db.Set<NumberEdition>().Where(e => e.TenantId == tenantId && e.CompanyId == companyId && e.SeriesId == seriesId)
            .OrderByDescending(e => e.Revision).FirstOrDefaultAsync(ct) ?? throw new TenantException(Reason.Conflict);

    public Task<DocumentResult> IssueDocument(Guid tenantId, Guid companyId, Guid seriesId, long edition, Guid requestId, DateOnly date,
        string? title, long netCents, string? manualNumber, CancellationToken ct) => InTransaction<DocumentResult>(async () =>
    {
        // Serialize the allocation with configuration, activation, grants and membership changes.
        var tenant = await Load(tenantId, true, ct);
        var company = await OpenSettings(tenant, companyId, ct);
        await RequireModule(tenantId, companyId, "M36", ct);
        var label = Normalize(title);
        if (edition < 1 || requestId == Guid.Empty || netCents is < 1 or > 99_999_999_999)
            throw new TenantException(Reason.Invalid);
        var net = netCents / 100m;
        var prior = await db.Set<CompanyDocument>().SingleOrDefaultAsync(d => d.TenantId == tenantId
            && d.CompanyId == companyId && d.RequestId == requestId, ct);
        if (prior is not null)
        {
            if (prior.SeriesId != seriesId || prior.Title != label || prior.DocumentDate != date || prior.NetAmount != net)
                throw new TenantException(Reason.Conflict);
            var saved = DecodeDocument(prior.Snapshot);
            if (saved.Edition != edition) throw new TenantException(Reason.Conflict);
            var original = await db.Set<NumberEdition>().SingleOrDefaultAsync(e => e.TenantId == tenantId
                && e.CompanyId == companyId && e.SeriesId == seriesId && e.Revision == edition, ct)
                ?? throw new TenantException(Reason.Conflict);
            if (manualNumber != (original.Mode == "manual" ? saved.Number : null))
                throw new TenantException(Reason.Conflict);
            return new(tenant.Revision, saved);
        }

        var series = await db.Set<NumberSeries>().SingleOrDefaultAsync(s => s.TenantId == tenantId
            && s.CompanyId == companyId && s.Id == seriesId, ct) ?? throw new TenantException(Reason.NotFound);
        var active = await CurrentEdition(tenantId, companyId, seriesId, ct);
        if (active.Revision != edition || series.Next > 999_999_999) throw new TenantException(Reason.Conflict);
        var header = await db.Set<Letterhead>().SingleAsync(h => h.TenantId == tenantId
            && h.CompanyId == companyId && h.Id == series.LetterheadId, ct);
        var rules = Jurisdictions.Select(features.SyntheticProfiles, series.Profile, date);
        var value = series.Next;
        if (active.Mode == "manual")
        {
            var offset = series.Prefix.Length + 1;
            if (manualNumber is null || manualNumber.Length - offset is < 1 or > 9
                || !long.TryParse(manualNumber.AsSpan(offset), NumberStyles.None, CultureInfo.InvariantCulture, out value)
                || numbering.Format(series.Prefix, value, active.Separator, active.Digits) != manualNumber)
                throw new TenantException(Reason.Invalid);
            if (value < series.Next) throw new TenantException(Reason.Conflict);
        }
        else if (manualNumber is not null) throw new TenantException(Reason.Invalid);
        var number = numbering.Format(series.Prefix, value, active.Separator, active.Digits)
            ?? throw new TenantException(Reason.Conflict);
        var tax = decimal.Round(net * rules.StandardRateBasisPoints / 10_000m, 2, MidpointRounding.AwayFromZero);
        var gross = net + tax;
        var document = new ConfiguredDocument(Guid.CreateVersion7(), edition, value, number, date, company.Name, header.Lines,
            label, netCents, decimal.ToInt64(tax * 100m), decimal.ToInt64(gross * 100m), rules, "cent-away-from-zero-v1");
        db.Entry(series).Property(s => s.Next).CurrentValue = checked(value + 1);
        db.Add(new CompanyDocument(tenantId, companyId, document.Id, seriesId, requestId, value, date,
            label, net, tax, gross, rules.Currency, JsonSerializer.Serialize(document)));
        Advance(tenant, tenant.Revision);
        Record(tenant, "document.issued", document.Id, companyId);
        await db.SaveChangesAsync(ct);
        return new(tenant.Revision, document);
    }, ct);

    public Task<ConfiguredDocument[]> Documents(Guid tenantId, Guid companyId, Guid seriesId, long? before,
        CancellationToken ct) => InTransaction(async () =>
    {
        var tenant = await Load(tenantId, false, ct);
        await OpenSettings(tenant, companyId, ct);
        await RequireModule(tenantId, companyId, "M36", ct);
        if (before is <= 0) throw new TenantException(Reason.Invalid);
        if (!await db.Set<NumberSeries>().AnyAsync(s => s.TenantId == tenantId && s.CompanyId == companyId
            && s.Id == seriesId, ct)) throw new TenantException(Reason.NotFound);
        var rows = await db.Set<CompanyDocument>().Where(d => d.TenantId == tenantId && d.CompanyId == companyId
            && d.SeriesId == seriesId && (before == null || d.Sequence < before))
            .OrderByDescending(d => d.Sequence).Take(25).Select(d => d.Snapshot).ToArrayAsync(ct);
        return rows.Select(DecodeDocument).ToArray();
    }, ct);

    public Task<ConfiguredDocument> ArchiveCopy(Guid tenantId, Guid companyId, Guid documentId, CancellationToken ct) =>
        InTransaction(async () =>
        {
            var tenant = await Load(tenantId, false, ct);
            await OpenSettings(tenant, companyId, ct);
            await RequireModule(tenantId, companyId, "M36", ct);
            await RequireModule(tenantId, companyId, "M28", ct);
            var snapshot = await db.Set<CompanyDocument>().Where(d => d.TenantId == tenantId
                && d.CompanyId == companyId && d.Id == documentId).Select(d => d.Snapshot).SingleOrDefaultAsync(ct)
                ?? throw new TenantException(Reason.NotFound);
            return DecodeDocument(snapshot);
        }, ct);
}
