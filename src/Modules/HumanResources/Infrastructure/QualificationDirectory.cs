using System.Data;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IQualificationDirectory
{
    private const string ReadQualifications = "personnel.qualification.read";
    private const string EditQualifications = "personnel.qualification.edit";
    private const string ManageQualifications = "personnel.qualification.manage";

    internal static bool MayReadQualifications(ModuleActor actor) =>
        actor.Can("personnel.staff.read") && actor.Can("personnel.qualifications.read");

    internal static bool MayEditQualifications(ModuleActor actor) =>
        MayReadQualifications(actor) && actor.Can("personnel.staff.edit") && actor.Can("personnel.qualifications.edit");

    internal static bool MayManageQualifications(ModuleActor actor) =>
        MayReadQualifications(actor) && actor.Can("personnel.staff.edit") && actor.Can("personnel.qualifications.manage");

    private Task<T> QualificationScope<T>(Guid tenant, Guid company, Guid? employee, string operation,
        Func<ModuleActor, Task<T>> action, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "personnel.read",
            actor => actor.Companies.Any(c => c.Id == company) && (operation switch
            {
                ReadQualifications => MayReadQualifications(actor),
                EditQualifications => MayEditQualifications(actor),
                ManageQualifications => MayManageQualifications(actor),
                _ => false
            }),
            async actor =>
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                if (operation != ReadQualifications)
                {
                    // Same order as reservations. The catalog is shared by all companies of a tenant.
                    var tenantKey = tenant.ToString("N");
                    var staffKey = $"{tenant:N}/{company:N}";
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.schedule'), hashtext({tenantKey}))", ct);
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.personnel'), hashtext({staffKey}))", ct);
                }
                if (employee is Guid person)
                {
                    if (!await Current(tenant, company).AnyAsync(r => r.EmployeeId == person, ct)) throw Missing();
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT set_config('craftos.employee_id', {person.ToString()}, true)", ct);
                }
                await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.operation', {operation}, true)", ct);
                return await action(actor);
            }, ct, operation == ReadQualifications ? IsolationLevel.RepeatableRead : IsolationLevel.ReadCommitted);

    private IQueryable<QualificationKind> Kinds(Guid tenant)
    {
        var all = db.Set<QualificationKind>().AsNoTracking().Where(k => k.TenantId == tenant);
        return all.Where(k => !all.Any(v => v.Id == k.Id && v.Revision > k.Revision));
    }

    private Task<QualificationType[]> TypeList(Guid tenant, CancellationToken ct) =>
        Kinds(tenant).OrderBy(k => k.Name).ThenBy(k => k.Id)
            .Select(k => new QualificationType(k.Id, k.Revision, k.Name, k.Active)).ToArrayAsync(ct);

    public Task<QualificationType[]> Types(Guid tenant, Guid company, CancellationToken ct) =>
        QualificationScope(tenant, company, null, ReadQualifications, _ => TypeList(tenant, ct), ct);

    public Task<QualificationType> CreateType(Guid tenant, Guid company, NewQualificationType input, CancellationToken ct) =>
        SaveType(tenant, company, null, 0, input.Name, true, ct);

    public Task<QualificationType> ReviseType(Guid tenant, Guid company, Guid id, ReviseQualificationType input,
        CancellationToken ct) => SaveType(tenant, company, id, input.Revision, input.Name, input.Active, ct);

    private Task<QualificationType> SaveType(Guid tenant, Guid company, Guid? id, long revision, string? name,
        bool? active, CancellationToken ct) =>
        QualificationScope(tenant, company, null, ManageQualifications, async actor =>
        {
            var label = EmployeeRules.Text(name?.Normalize(), 90);
            if (active is null) throw Invalid();
            var kinds = await TypeList(tenant, ct);
            if (id.HasValue)
            {
                var current = kinds.SingleOrDefault(k => k.Id == id) ?? throw Missing();
                if (revision != current.Revision) throw Conflict();
                if (label == current.Name && active == current.Active) return current;
            }
            if (kinds.Any(k => k.Id != id && string.Equals(k.Name, label, StringComparison.OrdinalIgnoreCase)))
                throw Conflict();
            var row = new QualificationKind(tenant, id ?? Guid.CreateVersion7(), revision + 1, label, active.Value,
                actor.UserId, DateTime.UtcNow);
            db.Add(row);
            await db.SaveChangesAsync(ct);
            return new QualificationType(row.Id, row.Revision, row.Name, row.Active);
        }, ct);

    private IQueryable<QualificationAssignment> Assignments(Guid tenant, Guid company, Guid employee) =>
        db.Set<QualificationAssignment>().AsNoTracking().Where(a =>
            a.TenantId == tenant && a.CompanyId == company && a.EmployeeId == employee);

    private IQueryable<QualificationAssignment> LatestAssignments(Guid tenant, Guid company, Guid employee)
    {
        var all = Assignments(tenant, company, employee);
        return all.Where(a => !all.Any(v => v.Id == a.Id && v.Revision > a.Revision));
    }

    public Task<QualificationFile> History(Guid tenant, Guid company, Guid employee, CancellationToken ct) =>
        QualificationScope(tenant, company, employee, ReadQualifications, async _ =>
        {
            var history = from a in Assignments(tenant, company, employee)
                          join k in db.Set<QualificationKind>().AsNoTracking()
                              on new { a.TenantId, Id = a.QualificationId, Revision = a.KindRevision }
                              equals new { k.TenantId, k.Id, k.Revision }
                          orderby a.Id descending, a.Revision descending
                          select new QualificationVersion(a.Id, a.Revision, a.QualificationId, k.Name,
                              a.ValidFrom, a.ValidThrough, a.Revoked, a.ActorMembershipId, a.OccurredAt);
            return new QualificationFile(await TypeList(tenant, ct), await history.ToArrayAsync(ct));
        }, ct);

    public Task<QualificationVersion> Assign(Guid tenant, Guid company, Guid employee, AssignQualification input,
        CancellationToken ct) =>
        QualificationScope(tenant, company, employee, EditQualifications, async actor =>
        {
            var kind = await Kind(tenant, input.QualificationId, ct);
            if (!kind.Active || kind.Revision != input.KindRevision) throw Conflict();
            return await AppendAssignment(actor, company, employee, Guid.CreateVersion7(), 1, kind,
                input.ValidFrom, input.ValidThrough, false, ct);
        }, ct);

    public Task<QualificationVersion> Correct(Guid tenant, Guid company, Guid employee, Guid id,
        CorrectQualification input, CancellationToken ct) =>
        ReviseAssignment(tenant, company, employee, id, input.Revision, input, ct);

    public Task<QualificationVersion> Revoke(Guid tenant, Guid company, Guid employee, Guid id,
        RevokeQualification input, CancellationToken ct) =>
        ReviseAssignment(tenant, company, employee, id, input.Revision, null, ct);

    private Task<QualificationVersion> ReviseAssignment(Guid tenant, Guid company, Guid employee, Guid id,
        long revision, CorrectQualification? correction, CancellationToken ct) =>
        QualificationScope(tenant, company, employee, EditQualifications, async actor =>
        {
            var prior = await LatestAssignments(tenant, company, employee).Where(a => a.Id == id)
                .Select(a => new { a.Revision, a.QualificationId, a.ValidFrom, a.ValidThrough, a.Revoked })
                .SingleOrDefaultAsync(ct) ?? throw Missing();
            if (prior.Revision != revision || prior.Revoked) throw Conflict();
            var kind = await Kind(tenant, prior.QualificationId, ct);
            return await AppendAssignment(actor, company, employee, id, revision + 1, kind,
                correction?.ValidFrom ?? prior.ValidFrom, correction?.ValidThrough ?? prior.ValidThrough,
                correction is null, ct);
        }, ct);

    private async Task<QualificationType> Kind(Guid tenant, Guid id, CancellationToken ct) =>
        await Kinds(tenant).Where(k => k.Id == id).Select(k => new QualificationType(k.Id, k.Revision, k.Name, k.Active))
            .SingleOrDefaultAsync(ct) ?? throw Missing();

    private async Task<QualificationVersion> AppendAssignment(ModuleActor actor, Guid company, Guid employee,
        Guid id, long revision, QualificationType kind, DateOnly from, DateOnly through, bool revoked, CancellationToken ct)
    {
        QualificationValidity.Window(kind.Id, from, through);
        if (!revoked && await LatestAssignments(actor.TenantId, company, employee).AnyAsync(a => !a.Revoked &&
            a.QualificationId == kind.Id && a.ValidFrom == from && a.ValidThrough == through, ct)) throw Conflict();
        var row = new QualificationAssignment(actor.TenantId, company, employee, id, revision, kind.Id, kind.Revision,
            from, through, revoked, actor.UserId, actor.MembershipId, DateTime.UtcNow);
        db.Add(row);
        await db.SaveChangesAsync(ct);
        return new(id, revision, kind.Id, kind.Name, from, through, revoked, actor.MembershipId, row.OccurredAt);
    }
}
