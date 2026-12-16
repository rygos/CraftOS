using CraftOS.Tenancy.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Tenancy.Contracts.V1.OrganizationChange;

namespace CraftOS.Tenancy;

public sealed partial class TenantService
{
    private IQueryable<Department> Departments(Guid tenantId, Guid companyId) =>
        db.Set<Department>().Where(d => d.TenantId == tenantId && d.CompanyId == companyId);

    private IQueryable<Team> Teams(Guid tenantId, Guid companyId) =>
        db.Set<Team>().Where(t => t.TenantId == tenantId && t.CompanyId == companyId);

    private async Task<Guid> WriteDepartment(Tenant tenant, SaveDepartment change, CancellationToken ct)
    {
        var company = await OpenCompany(tenant.Id, change.CompanyId, ct);
        if (change.BranchId is Guid branchId && !await db.Set<Branch>().AnyAsync(b =>
                b.TenantId == tenant.Id && b.CompanyId == company.Id && b.Id == branchId, ct))
            throw new TenantException(Reason.NotFound);

        var department = new Department(tenant.Id, company.Id, change.Id ?? Guid.CreateVersion7(),
            Normalize(change.Name), change.BranchId);
        if (change.Id is null) db.Add(department);
        else
        {
            var current = await Departments(tenant.Id, company.Id).SingleOrDefaultAsync(d => d.Id == department.Id, ct)
                ?? throw new TenantException(Reason.NotFound);
            db.Entry(current).CurrentValues.SetValues(department);
        }
        Record(tenant, change.Id is null ? "department.created" : "department.updated", department.Id, company.Id);
        return company.Id;
    }

    private async Task<Guid> WriteTeam(Tenant tenant, SaveTeam change, CancellationToken ct)
    {
        var company = await OpenCompany(tenant.Id, change.CompanyId, ct);
        if (change.DepartmentId is Guid departmentId &&
            !await Departments(tenant.Id, company.Id).AnyAsync(d => d.Id == departmentId, ct))
            throw new TenantException(Reason.NotFound);

        var team = new Team(tenant.Id, company.Id, change.Id ?? Guid.CreateVersion7(),
            Normalize(change.Name), change.DepartmentId);
        if (change.Id is null) db.Add(team);
        else
        {
            var current = await Teams(tenant.Id, company.Id).SingleOrDefaultAsync(t => t.Id == team.Id, ct)
                ?? throw new TenantException(Reason.NotFound);
            db.Entry(current).CurrentValues.SetValues(team);
        }
        Record(tenant, change.Id is null ? "team.created" : "team.updated", team.Id, company.Id);
        return company.Id;
    }
}
