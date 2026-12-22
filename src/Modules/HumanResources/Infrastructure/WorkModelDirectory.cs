using System.Data;
using CraftOS.Context;
using CraftOS.HumanResources.Contracts.V1;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;

namespace CraftOS.HumanResources;

public sealed partial class EmployeeDirectory : IWorkModelDirectory, IOwnWorkModels
{
    internal static bool MayReadWorkModels(ModuleActor actor) =>
        actor.Can("personnel.staff.read") && actor.Can("personnel.workmodels.read");

    internal static bool MayEditWorkModels(ModuleActor actor) =>
        MayReadWorkModels(actor) && actor.Can("personnel.staff.edit") && actor.Can("personnel.workmodels.edit");

    private Task<T> ModelScope<T>(Guid tenant, Guid company, Guid? employee, bool write,
        Func<ModuleActor, Task<T>> action, CancellationToken ct, bool requireActive = false) =>
        db.RunScoped(gate, tenant, "personnel.read",
            actor => actor.Companies.Any(c => c.Id == company) &&
                (write ? MayEditWorkModels(actor) : MayReadWorkModels(actor)),
            async actor =>
            {
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                if (write)
                {
                    // Same HR lock as personnel changes, before resolving staff and latest revisions.
                    var key = $"{tenant:N}/{company:N}";
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('craftos.personnel'), hashtext({key}))", ct);
                }
                if (employee is Guid person)
                {
                    if (!await Current(tenant, company).AnyAsync(r => r.EmployeeId == person &&
                        (!requireActive || r.Active), ct)) throw Missing();
                    await db.Database.ExecuteSqlAsync(
                        $"SELECT set_config('craftos.employee_id', {person.ToString()}, true)", ct);
                }
                var operation = write ? "personnel.workmodel.edit" : "personnel.workmodel.read";
                await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.operation', {operation}, true)", ct);
                return await action(actor);
            }, ct, write ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead);

    private IQueryable<WorkModel> ModelRows(Guid tenant, Guid company) =>
        db.Set<WorkModel>().AsNoTracking().Where(m => m.TenantId == tenant && m.CompanyId == company);

    private static IQueryable<WorkModelVersion> ModelView(IQueryable<WorkModel> rows) =>
        rows.Select(m => new WorkModelVersion(m.Id, m.Revision, new WorkModelInput(m.Name,
            new WeekTargets(m.Monday, m.Tuesday, m.Wednesday, m.Thursday, m.Friday, m.Saturday, m.Sunday),
            m.CreditWork, m.CreditTravel, m.CreditBreak, m.MaximumShiftMinutes, m.MinimumRestMinutes),
            m.ActorMembershipId, m.OccurredAt));

    public Task<WorkModelVersion[]> Models(Guid tenant, Guid company, CancellationToken ct) =>
        ModelScope(tenant, company, null, false, _ => ModelView(ModelRows(tenant, company)
            .OrderByDescending(m => m.Id).ThenByDescending(m => m.Revision)).ToArrayAsync(ct), ct);

    public Task<WorkModelVersion> CreateModel(Guid tenant, Guid company, WorkModelInput input, CancellationToken ct) =>
        SaveModel(tenant, company, null, 0, input, ct);

    public Task<WorkModelVersion> ReviseModel(Guid tenant, Guid company, Guid id, ReviseWorkModel input,
        CancellationToken ct) => SaveModel(tenant, company, id, input.Revision, input.Details, ct);

    private Task<WorkModelVersion> SaveModel(Guid tenant, Guid company, Guid? id, long revision,
        WorkModelInput? input, CancellationToken ct) =>
        ModelScope(tenant, company, null, true, async actor =>
        {
            var details = WorkModelRules.Validate(input);
            var rows = ModelRows(tenant, company);
            var models = await ModelView(rows.Where(m => !rows.Any(v => v.Id == m.Id && v.Revision > m.Revision)))
                .ToArrayAsync(ct);
            long next = 1;
            if (id.HasValue)
            {
                var prior = models.SingleOrDefault(m => m.Id == id) ?? throw Missing();
                next = WorkModelRules.Next(revision, prior.Revision);
                if (details == prior.Details) return prior;
            }
            if (models.Any(m => m.Id != id &&
                string.Equals(m.Details.Name, details.Name, StringComparison.OrdinalIgnoreCase))) throw Conflict();

            var key = id ?? Guid.CreateVersion7();
            var now = DateTime.UtcNow;
            var w = details.Targets;
            db.Add(new WorkModel(tenant, company, key, next, details.Name, w.Monday, w.Tuesday, w.Wednesday,
                w.Thursday, w.Friday, w.Saturday, w.Sunday, details.CreditWork, details.CreditTravel, details.CreditBreak,
                details.MaximumShiftMinutes, details.MinimumRestMinutes, actor.UserId, actor.MembershipId, now));
            await db.SaveChangesAsync(ct);
            return new WorkModelVersion(key, next, details, actor.MembershipId, now);
        }, ct);

    private static IQueryable<WorkAssignmentVersion> AssignmentView(IQueryable<WorkAssignment> rows) =>
        rows.Select(a => new WorkAssignmentVersion(a.Id, a.Revision,
            new WorkAssignmentInput(a.ModelId, a.ModelRevision, a.From, a.UntilExclusive), a.Revoked,
            a.ActorMembershipId, a.OccurredAt));

    public Task<WorkAssignmentVersion[]> Assignments(Guid tenant, Guid company, Guid employee, CancellationToken ct) =>
        ModelScope(tenant, company, employee, false, _ => AssignmentView(db.Set<WorkAssignment>().AsNoTracking()
            .Where(a => a.TenantId == tenant && a.CompanyId == company && a.EmployeeId == employee)
            .OrderByDescending(a => a.Id).ThenByDescending(a => a.Revision)).ToArrayAsync(ct), ct);

    public Task<WorkAssignmentVersion> AssignModel(Guid tenant, Guid company, Guid employee,
        WorkAssignmentInput input, CancellationToken ct) =>
        SaveAssignment(tenant, company, employee, null, 0, input ?? throw Invalid(), ct);

    public Task<WorkAssignmentVersion> ReviseAssignment(Guid tenant, Guid company, Guid employee, Guid id,
        ReviseWorkAssignment input, CancellationToken ct) =>
        SaveAssignment(tenant, company, employee, id, input.Revision, input.Details ?? throw Invalid(), ct);

    public Task<WorkAssignmentVersion> RevokeAssignment(Guid tenant, Guid company, Guid employee, Guid id,
        RevokeWorkAssignment input, CancellationToken ct) =>
        SaveAssignment(tenant, company, employee, id, input.Revision, null, ct);

    private Task<WorkAssignmentVersion> SaveAssignment(Guid tenant, Guid company, Guid employee, Guid? id,
        long revision, WorkAssignmentInput? input, CancellationToken ct) =>
        ModelScope(tenant, company, employee, true, async actor =>
        {
            var current = await AssignmentView(WorkModelSelection.Current(db.Set<WorkAssignment>().AsNoTracking(),
                tenant, company, employee)).ToArrayAsync(ct);
            long next = 1;
            var revoked = input is null;
            if (id.HasValue)
            {
                var prior = current.SingleOrDefault(a => a.Id == id) ?? throw Missing();
                if (prior.Revoked) throw Conflict();
                next = WorkModelRules.Next(revision, prior.Revision);
                if (input == prior.Details) return prior;
                input ??= prior.Details;
            }
            // Revoking a conflicting assignment must also be possible when importing an ambiguous history.
            var details = WorkModelRules.Validate(input, revoked ? [] : current.Where(a => a.Id != id));
            if (!await ModelRows(tenant, company).AnyAsync(m =>
                m.Id == details.ModelId && m.Revision == details.ModelRevision, ct)) throw Missing();

            var key = id ?? Guid.CreateVersion7();
            var now = DateTime.UtcNow;
            db.Add(new WorkAssignment(tenant, company, employee, key, next, details.ModelId, details.ModelRevision,
                details.From, details.UntilExclusive, revoked, actor.UserId, actor.MembershipId, now));
            await db.SaveChangesAsync(ct);
            return new WorkAssignmentVersion(key, next, details, revoked, actor.MembershipId, now);
        }, ct, requireActive: input is not null);

    Task<AssignedWorkModel[]> IOwnWorkModels.ForDay(Guid tenant, Guid company, Guid employee, DateOnly day,
        DateOnly first, DateOnly last, CancellationToken ct) =>
        db.RunScoped(gate, tenant, "personnel.read", actor => actor.Can("timetracking.self.read") &&
            actor.Can("timetracking.self.evaluate") && actor.Companies.Any(c => c.Id == company),
            async actor =>
            {
                if (first > day || last < day) throw Invalid();
                await db.Database.ExecuteSqlAsync(
                    $"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
                var matches = await Current(tenant, company)
                    .Where(r => r.Active && r.MembershipId == actor.MembershipId)
                    .Select(r => r.EmployeeId).Take(2).ToArrayAsync(ct);
                if (matches.Length != 1 || matches[0] != employee || employee == Guid.Empty) throw Forbidden();
                await db.Database.ExecuteSqlAsync($"""
                    SELECT set_config('craftos.employee_id', {employee.ToString()}, true),
                           set_config('craftos.operation', 'personnel.workmodel.self', true)
                    """, ct);
                return await WorkModelSelection.Overlapping(db.Set<WorkAssignment>().AsNoTracking(),
                    ModelRows(tenant, company), tenant, company, employee, day, first, last).ToArrayAsync(ct);
            }, ct);
}
