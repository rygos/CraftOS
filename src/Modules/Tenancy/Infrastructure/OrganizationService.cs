using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Tenancy.Contracts.V1.OrganizationChange;

namespace CraftOS.Tenancy;

public sealed partial class TenantService
{
    public Task<OrganizationView> ReadOrganization(Guid tenantId, Guid? companyId, CancellationToken ct) =>
        InTransaction(async () =>
        {
            var tenant = await Load(tenantId, false, ct);
            if (companyId is Guid id) await OpenCompany(tenant.Id, id, ct);
            return await DirectoryView(tenant, companyId, ct);
        }, ct);

    public Task<OrganizationView> ChangeOrganization(Guid tenantId, long revision, OrganizationChange change, CancellationToken ct) =>
        InTransaction(async () =>
        {
            var operation = change is SaveGroup ? Operation.EditGroups : Operation.Manage;
            var tenant = await BeginChange(tenantId, revision, operation, ct);
            Guid? selected = change switch
            {
                SaveGroup group => await WriteGroup(tenant, group, ct),
                SaveCompany company => await WriteCompany(tenant, company, ct),
                SaveBranch branch => await WriteBranch(tenant, branch, ct),
                SaveDepartment department => await WriteDepartment(tenant, department, ct),
                SaveTeam team => await WriteTeam(tenant, team, ct),
                SetAccess access => await WriteAccess(tenant, access, ct),
                SetFields fields => await WriteFields(tenant, fields, ct),
                _ => throw new TenantException(Reason.Invalid)
            };
            await db.SaveChangesAsync(ct);
            return await DirectoryView(tenant, selected, ct);
        }, ct);

    private sealed class GrantedCompany
    {
        public required Company Company { get; init; }
        public required CompanyAccess Grant { get; init; }
    }

    private IQueryable<GrantedCompany> GrantedCompanies(Guid tenantId) =>
        from company in db.Set<Company>()
        join grant in db.Set<CompanyAccess>() on new { company.TenantId, company.Id }
            equals new { grant.TenantId, Id = grant.CompanyId }
        where company.TenantId == tenantId && grant.UserId == actor.UserId
        select new GrantedCompany { Company = company, Grant = grant };

    // A company is opened only after the current tenant membership and the specific grant are verified.
    private async Task<Company> OpenCompany(Guid tenantId, Guid companyId, CancellationToken ct)
    {
        var row = await GrantedCompanies(tenantId).Select(c => c.Company).SingleOrDefaultAsync(c => c.Id == companyId, ct)
            ?? throw new TenantException(Reason.NotFound);
        await SelectCompany(row.Id, ct);
        return row;
    }

    private Task SelectCompany(Guid id, CancellationToken ct) => db.Database.ExecuteSqlAsync(
        $"SELECT pg_catalog.set_config('craftos.company_id', {id.ToString()}, true)", ct);

    private async Task<OrganizationView> DirectoryView(Tenant tenant, Guid? selected, CancellationToken ct)
    {
        var groups = await db.Set<CompanyGroup>().Where(g => g.TenantId == tenant.Id)
            .OrderBy(g => g.Name).ThenBy(g => g.Id).Select(g => new GroupView(g.Id, g.Name)).ToArrayAsync(ct);
        var visible = await GrantedCompanies(tenant.Id).OrderBy(c => c.Company.Name).ThenBy(c => c.Company.Id).ToArrayAsync(ct);
        var companies = visible.Select(c => new CompanyItem(c.Company.Id, c.Company.Name, c.Company.GroupId)).ToArray();
        CompanyView? details = null;
        if (selected is Guid id)
        {
            var item = visible.SingleOrDefault(c => c.Company.Id == id) ?? throw new TenantException(Reason.NotFound);
            var company = item.Company;
            var rights = Rights(tenant, item.Grant);
            var profile = await ProjectCompany(company, rights, ct);
            var branches = await db.Set<Branch>().Where(b => b.TenantId == tenant.Id && b.CompanyId == id)
                .OrderBy(b => b.Code).Select(b => new BranchView(b.Id, b.Code, b.Name)).ToArrayAsync(ct);
            CompanyAccessView[] access = tenant.CreatorId == actor.UserId ? await AccessList(tenant, id, ct) : [];
            var departments = await Departments(tenant.Id, id).OrderBy(d => d.Name).ThenBy(d => d.Id)
                .Select(d => new DepartmentView(d.Id, d.Name, d.BranchId)).ToArrayAsync(ct);
            var teams = await Teams(tenant.Id, id).OrderBy(t => t.Name).ThenBy(t => t.Id)
                .Select(t => new TeamView(t.Id, t.Name, t.DepartmentId)).ToArrayAsync(ct);
            details = new(id, company.Name, company.GroupId, profile.LegalForm, profile.Seat, rights.Editable, access, branches,
                departments, teams);
        }
        return new(tenant.Revision, groups, companies, details);
    }

    private Task<CompanyAccessView[]> AccessList(Tenant tenant, Guid id, CancellationToken ct) =>
        (from member in db.Set<Membership>()
         where member.TenantId == tenant.Id && member.UserId != tenant.CreatorId
         join grant in db.Set<CompanyAccess>().Where(g => g.CompanyId == id)
             on new { member.TenantId, member.UserId } equals new { grant.TenantId, grant.UserId } into rights
         from grant in rights.DefaultIfEmpty()
         orderby member.UserId
         select new CompanyAccessView(member.UserId, grant != null,
             grant == null ? "hidden" : grant.LegalFormAccess, grant == null ? "hidden" : grant.SeatAccess)).ToArrayAsync(ct);

    private async Task<CompanyProfile> Profile(Guid tenantId, Guid companyId, CancellationToken ct) =>
        await db.Set<CompanyProfile>().SingleOrDefaultAsync(p => p.TenantId == tenantId && p.CompanyId == companyId, ct)
            ?? throw new TenantException(Reason.NotFound);

    private async Task<CompanyGroup> Group(Guid tenantId, Guid groupId, CancellationToken ct) =>
        await db.Set<CompanyGroup>().SingleOrDefaultAsync(g => g.TenantId == tenantId && g.Id == groupId, ct)
            ?? throw new TenantException(Reason.NotFound);

    private async Task<Guid?> WriteGroup(Tenant tenant, SaveGroup change, CancellationToken ct)
    {
        var name = Normalize(change.Name);
        var id = change.Id ?? Guid.CreateVersion7();
        if (change.Id is null) db.Add(new CompanyGroup(tenant.Id, id, name));
        else db.Entry(await Group(tenant.Id, id, ct)).Property(g => g.Name).CurrentValue = name;
        Record(tenant, change.Id is null ? "group.created" : "group.renamed", id);
        return null;
    }

    private async Task<Guid> WriteCompany(Tenant tenant, SaveCompany change, CancellationToken ct, Guid? reservedId = null)
    {
        if (change.GroupId is Guid groupId) await Group(tenant.Id, groupId, ct);
        var id = change.Id ?? reservedId ?? Guid.CreateVersion7();
        var company = new Company(tenant.Id, id, Normalize(change.Name), change.GroupId);
        var profile = new CompanyProfile(tenant.Id, id, Normalize(change.LegalForm), Normalize(change.Seat));
        if (change.Id is null)
        {
            if (reservedId is null && await Draft(tenant.Id, ct) is { CompanyName: not null } draft)
                db.Entry(draft).CurrentValues.SetValues(draft.Close(null));
            await SelectCompany(id, ct);
            db.Add(company);
            db.Add(profile);
            db.Add(new CompanyAccess(tenant.Id, id, actor.UserId));
        }
        else
        {
            db.Entry(await OpenCompany(tenant.Id, id, ct)).CurrentValues.SetValues(company);
            db.Entry(await Profile(tenant.Id, id, ct)).CurrentValues.SetValues(profile);
        }
        Record(tenant, change.Id is null ? "company.created" : "company.updated", change.GroupId, id);
        return id;
    }

    private static string BranchCode(string? value)
    {
        var code = Normalize(value).ToUpperInvariant();
        if (code.Length > 24 || code.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')))
            throw new TenantException(Reason.Invalid);
        return code;
    }

    private async Task<Guid> WriteBranch(Tenant tenant, SaveBranch change, CancellationToken ct)
    {
        var company = await OpenCompany(tenant.Id, change.CompanyId, ct);
        var code = BranchCode(change.Code);
        var branch = new Branch(tenant.Id, company.Id, change.Id ?? Guid.CreateVersion7(), code, Normalize(change.Name));
        if (change.Id is null) db.Add(branch);
        else
        {
            var current = await db.Set<Branch>().SingleOrDefaultAsync(b => b.TenantId == tenant.Id
                && b.CompanyId == company.Id && b.Id == branch.Id, ct) ?? throw new TenantException(Reason.NotFound);
            db.Entry(current).CurrentValues.SetValues(branch);
        }
        Record(tenant, change.Id is null ? "branch.created" : "branch.updated", branch.Id, company.Id);
        return company.Id;
    }

    private async Task<Guid> WriteAccess(Tenant tenant, SetAccess change, CancellationToken ct)
    {
        var company = await OpenCompany(tenant.Id, change.CompanyId, ct);
        if (change.UserId == tenant.CreatorId) throw new TenantException(Reason.Conflict);
        if (!await db.Set<Membership>().AnyAsync(m => m.TenantId == tenant.Id && m.UserId == change.UserId, ct))
            throw new TenantException(Reason.Invalid);
        var grant = await db.Set<CompanyAccess>().SingleOrDefaultAsync(a => a.TenantId == tenant.Id
            && a.CompanyId == company.Id && a.UserId == change.UserId, ct);
        if (change.Include == (grant is not null)) throw new TenantException(Reason.Conflict);
        if (grant is null) db.Add(new CompanyAccess(tenant.Id, company.Id, change.UserId));
        else db.Remove(grant);
        Record(tenant, change.Include ? "company.access.granted" : "company.access.revoked", change.UserId, company.Id);
        return company.Id;
    }
}
