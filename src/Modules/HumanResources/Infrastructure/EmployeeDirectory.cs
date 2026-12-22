using System.Data;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory(HumanResourcesDbContext db, ITenantGate gate, IWorkplaceDirectory units)
    : IEmployeeDirectory
{
    private static bool CanLink(ModuleActor actor) =>
        actor.Can("personnel.staff.edit") && actor.Can("personnel.accounts.assign");

    public Task<StaffAccess> Access(Guid tenant, CancellationToken ct) =>
        gate.WithActor(tenant, actor =>
        {
            if (!actor.Can("personnel.staff.read")) throw Forbidden();
            return Task.FromResult(new StaffAccess(actor.Companies.Select(c => new StaffCompany(c.Id, c.Name)).ToArray(),
                actor.Can("personnel.staff.edit"), CanLink(actor))
            {
                CanReadWorkModels = MayReadWorkModels(actor),
                CanEditWorkModels = MayEditWorkModels(actor),
                CanReadAbsences = MayReadAbsences(actor),
                CanEditAbsences = MayEditAbsences(actor),
                CanReadQualifications = MayReadQualifications(actor),
                CanEditQualifications = MayEditQualifications(actor),
                CanManageQualifications = MayManageQualifications(actor)
            });
        }, ct);

    private Task<T> Scope<T>(Guid tenant, Guid company, bool write, Func<ModuleActor, Task<T>> action,
        CancellationToken ct) =>
        db.RunScoped(gate, tenant, write ? "personnel.edit" : "personnel.read",
            actor => actor.Can("personnel.staff.read") && (!write || actor.Can("personnel.staff.edit")) &&
                actor.Companies.Any(c => c.Id == company),
            async actor =>
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                if (write)
                {
                    var key = $"{tenant:N}/{company:N}";
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.personnel'), hashtext({key}))", ct);
                }
                return await action(actor);
            }, ct, write ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead);

    private IQueryable<EmployeeRevision> Current(Guid tenant, Guid company)
    {
        var versions = db.Set<EmployeeRevision>().AsNoTracking().Where(r => r.TenantId == tenant && r.CompanyId == company);
        return versions.Where(r => !versions.Any(v => v.EmployeeId == r.EmployeeId && v.Revision > r.Revision));
    }

    public Task<StaffPage> List(Guid tenant, Guid company, string? term, bool? active, Guid? after, CancellationToken ct) =>
        Scope(tenant, company, false, async actor =>
        {
            var links = CanLink(actor);
            var workplace = await units.Read(tenant, company, links, ct);
            var current = Current(tenant, company);
            var counts = await current.GroupBy(r => r.Active).Select(g => new { Active = g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Active, g => g.Count, ct);
            var rows = from r in current
                       join root in db.Set<Employee>().AsNoTracking()
                           on new { r.TenantId, r.CompanyId, Id = r.EmployeeId } equals new { root.TenantId, root.CompanyId, root.Id }
                       select new { Detail = r, root.Number };
            if (active.HasValue) rows = rows.Where(r => r.Detail.Active == active.Value);
            if (!string.IsNullOrWhiteSpace(term))
            {
                var text = EmployeeRules.Text(term, 120).ToLowerInvariant();
                rows = rows.Where(r => r.Number.ToLower().Contains(text) ||
                    r.Detail.Name.ToLower().Contains(text) || r.Detail.Job.ToLower().Contains(text));
            }
            if (after.HasValue) rows = rows.Where(r => r.Detail.EmployeeId.CompareTo(after.Value) > 0);
            var page = await rows.OrderBy(r => r.Detail.EmployeeId).Take(41).ToArrayAsync(ct);
            var items = page.Take(40).Select(r => View(r.Number, r.Detail, links)).ToArray();
            return new StaffPage(workplace, items, page.Length > 40 ? items[^1].Id : null,
                counts.GetValueOrDefault(true), counts.GetValueOrDefault(false));
        }, ct);

    public Task<EmployeeView> Register(Guid tenant, Guid company, RegisterEmployee input, CancellationToken ct) =>
        Scope(tenant, company, true, async actor =>
        {
            var root = new Employee(tenant, Guid.CreateVersion7(), company, EmployeeRules.Number(input.Number),
                actor.UserId, DateTime.UtcNow);
            if (input.Details?.Active != true) throw Invalid();
            db.Add(root);
            return await Write(root, actor, null, input.Details, ct);
        }, ct);

    public Task<EmployeeView> Revise(Guid tenant, Guid company, Guid id, ReviseEmployee input, CancellationToken ct) =>
        Scope(tenant, company, true, async actor =>
        {
            var root = await db.Set<Employee>().SingleOrDefaultAsync(e =>
                e.TenantId == tenant && e.CompanyId == company && e.Id == id, ct) ?? throw Missing();
            var previous = await Current(tenant, company).SingleAsync(r => r.EmployeeId == id, ct);
            if (input.Revision != previous.Revision) throw Conflict();
            return await Write(root, actor, previous, input.Details, ct);
        }, ct);

    private async Task<EmployeeView> Write(Employee root, ModuleActor actor, EmployeeRevision? previous,
        EmployeeDetails? input, CancellationToken ct)
    {
        var links = CanLink(actor);
        var workplace = await units.Read(root.TenantId, root.CompanyId, links && input?.ChangeAccount == true, ct);
        var details = EmployeeRules.Validate(input, workplace, previous?.MembershipId, links);
        if (details.MembershipId is Guid member && await Current(root.TenantId, root.CompanyId)
            .AnyAsync(r => r.EmployeeId != root.Id && r.MembershipId == member, ct)) throw Conflict();
        var row = new EmployeeRevision(root.TenantId, root.Id, root.CompanyId, (previous?.Revision ?? 0) + 1,
            details.Name!, details.Job!, details.BranchId, details.TeamId, details.MembershipId, details.Active!.Value,
            actor.UserId, DateTime.UtcNow);
        db.Add(row);
        await db.SaveChangesAsync(ct);
        return View(root.Number, row, links);
    }

    private static EmployeeView View(string number, EmployeeRevision r, bool links) =>
        new(r.EmployeeId, number, r.Revision, r.Name, r.Job, r.BranchId, r.TeamId, r.Active,
            links ? r.MembershipId : null, r.OccurredAt);
}
