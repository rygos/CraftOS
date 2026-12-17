using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Tenancy.Contracts.V1.OrganizationChange;

namespace CraftOS.Tenancy;

public sealed partial class TenantService
{
    private sealed record FieldRights(string LegalForm, string Seat)
    {
        public bool ReadLegal => LegalForm is "read" or "edit";
        public bool ReadSeat => Seat is "read" or "edit";
        public string[] Editable => new[] { "legalForm", "seat" }.Where(CanEdit).ToArray();
        public bool CanEdit(string field) => field switch
        {
            "legalForm" => LegalForm == "edit",
            "seat" => Seat == "edit",
            _ => false
        };
    }

    private static FieldRights Rights(Tenant tenant, CompanyAccess grant) => grant.UserId == tenant.CreatorId
        ? new("edit", "edit") : new(grant.LegalFormAccess, grant.SeatAccess);

    private Task<CompanyAccess> MyGrant(Guid tenantId, Guid companyId, CancellationToken ct) =>
        db.Set<CompanyAccess>().SingleAsync(g => g.TenantId == tenantId && g.CompanyId == companyId && g.UserId == actor.UserId, ct);

    private async Task<CompanyRow> ProjectCompany(Company company, FieldRights rights, CancellationToken ct)
    {
        // Keep the same projection for details, matches and exported data. A hidden value cannot cause a match.
        if (!rights.ReadLegal && !rights.ReadSeat) return new(company.Id, company.Name, null, null);
        var profile = await db.Set<CompanyProfile>().Where(p =>
                p.TenantId == company.TenantId && p.CompanyId == company.Id)
            .Select(p => new { LegalForm = rights.ReadLegal ? p.LegalForm : null, Seat = rights.ReadSeat ? p.Seat : null })
            .SingleOrDefaultAsync(ct) ?? throw new TenantException(Reason.NotFound);
        return new(company.Id, company.Name, profile.LegalForm, profile.Seat);
    }

    public Task<byte[]> Export(Guid tenantId, Guid companyId, CancellationToken ct) =>
        InTransaction(async () =>
        {
            var tenant = await Load(tenantId, false, ct);
            var company = await OpenCompany(tenant.Id, companyId, ct);
            var row = await ProjectCompany(company, Rights(tenant, await MyGrant(tenant.Id, companyId, ct)), ct);
            var membership = await db.Set<Membership>().Where(m => m.TenantId == tenant.Id && m.UserId == actor.UserId)
                .Select(m => m.Id).SingleAsync(ct);
            return await exports.Submit(new(tenant.Id, company.Id, actor.UserId, membership, tenant.Revision, row), ct);
        }, ct);

    public Task<CompanyPage> Search(Guid tenantId, string? query, Guid? after, CancellationToken ct) =>
        InTransaction(async () =>
        {
            var tenant = await Load(tenantId, false, ct);
            if (query is null || query.Length > 120 || query.Any(char.IsControl) || after == Guid.Empty)
                throw new TenantException(Reason.Invalid);
            const int pageSize = 25;
            var filter = query.Trim();
            var visible = GrantedCompanies(tenantId);
            if (after is Guid cursor) visible = visible.Where(c => c.Company.Id.CompareTo(cursor) > 0);
            var rows = await visible.OrderBy(c => c.Company.Id).Take(pageSize + 1).ToArrayAsync(ct);
            var matches = new List<CompanyRow>();
            foreach (var item in rows.Take(pageSize))
            {
                await SelectCompany(item.Company.Id, ct);
                var row = await ProjectCompany(item.Company, Rights(tenant, item.Grant), ct);
                if (row.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                    || row.LegalForm?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true
                    || row.Seat?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true)
                    matches.Add(row);
            }
            return new CompanyPage(matches.ToArray(), rows.Length > pageSize ? rows[pageSize - 1].Company.Id : null);
        }, ct);

    private async Task<Guid> WriteFields(Tenant tenant, SetFields change, CancellationToken ct)
    {
        var company = await OpenCompany(tenant.Id, change.CompanyId, ct);
        if (change.UserId == tenant.CreatorId) throw new TenantException(Reason.Conflict);
        if (change.LegalForm is not ("hidden" or "read" or "edit") || change.Seat is not ("hidden" or "read" or "edit")
            || !await db.Set<Membership>().AnyAsync(m => m.TenantId == tenant.Id && m.UserId == change.UserId, ct))
            throw new TenantException(Reason.Invalid);
        var old = await db.Set<CompanyAccess>().SingleOrDefaultAsync(g =>
            g.TenantId == tenant.Id && g.CompanyId == company.Id && g.UserId == change.UserId, ct);
        var next = new CompanyAccess(tenant.Id, company.Id, change.UserId, change.LegalForm, change.Seat);
        if (old is null) db.Add(next);
        else db.Entry(old).CurrentValues.SetValues(next);
        Record(tenant, "company.fields.assigned", change.UserId, company.Id);
        return company.Id;
    }

    public Task<OrganizationView> EditField(Guid tenantId, Guid companyId, long revision, string field, string? value, CancellationToken ct) =>
        InTransaction(async () =>
        {
            var tenant = await Load(tenantId, true, ct);
            if (actor.TokenMembershipId is not null) throw new TenantException(Reason.Forbidden);
            var company = await OpenCompany(tenantId, companyId, ct);
            var rights = Rights(tenant, await MyGrant(tenant.Id, company.Id, ct));
            if (!rights.CanEdit(field)) throw new TenantException(Reason.Forbidden);
            Advance(tenant, revision);
            var profile = await Profile(tenant.Id, company.Id, ct);
            if (field == "legalForm") db.Entry(profile).Property(p => p.LegalForm).CurrentValue = Normalize(value);
            else db.Entry(profile).Property(p => p.Seat).CurrentValue = Normalize(value);
            Record(tenant, field == "legalForm" ? "company.legal_form.updated" : "company.seat.updated", null, company.Id);
            await db.SaveChangesAsync(ct);
            return await DirectoryView(tenant, company.Id, ct);
        }, ct);
}
