using CraftOS.CRM.Contracts.V1;
using CraftOS.Communication.Contracts.V1;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.Communication;

public sealed partial class MessageStore : IInternalTasks
{
    private static CustomerException Hidden() => new(CustomerError.NotFound);
    private static CustomerException InvalidTask() => new(CustomerError.Invalid);
    private static CustomerException TaskConflict() => new(CustomerError.Conflict);

    private async Task<TaskMember[]> Members(Guid tenant, Guid customer, Guid messageId, CancellationToken ct)
    {
        var source = await InScope(tenant, customer, false, async (scope, messages) =>
        {
            if (!scope.Rights.Activity.EditInternalTasks) throw new CustomerException(CustomerError.Forbidden);
            var row = await messages.SingleOrDefaultAsync(m => m.Id == messageId, ct) ?? throw Hidden();
            return (row.CompanyId, row.Private, scope.ActorId);
        }, ct);
        var members = await directory.Available(tenant, source.CompanyId, ct);
        return source.Private ? members.Where(m => m.Person.UserId == source.ActorId).ToArray() : members;
    }

    public async Task<TaskPerson[]> People(Guid tenantId, Guid customerId, Guid messageId, CancellationToken ct) =>
        (await Members(tenantId, customerId, messageId, ct)).Select(m => m.Person).ToArray();

    private IQueryable<AssignedTask> Assigned(CustomerScope scope, Guid customer)
    {
        var companies = scope.Companies.Select(c => c.Id).ToArray();
        return db.Set<AssignedTask>().AsNoTracking()
            .Where(t => t.TenantId == scope.TenantId && t.CustomerId == customer &&
                (t.CompanyId == null || companies.Contains(t.CompanyId.Value)) &&
                ((t.ActorId == scope.ActorId && t.ActorMembership == scope.MembershipId) ||
                 (t.ResponsibleId == scope.ActorId && t.ResponsibleMembership == scope.MembershipId)));
    }

    private static InternalTask Describe(AssignedTask task, CustomerScope scope, DateTime? completed, bool visible) =>
        new(task.Id, task.Title, task.Due, new(task.ResponsibleId, task.ResponsibleName), task.CreatedAt, completed,
            visible ? task.MessageId : null, completed == null && scope.Rights.Activity.EditInternalTasks &&
            task.ResponsibleId == scope.ActorId && task.ResponsibleMembership == scope.MembershipId);

    public async Task<InternalTask> Assign(Guid tenantId, Guid customerId, Guid messageId, AssignTask input,
        CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.Due == default || string.IsNullOrWhiteSpace(input.Title)
            || input.Title.Length > 160 || input.Title.Any(char.IsControl)) throw InvalidTask();
        var staff = await Members(tenantId, customerId, messageId, ct);
        var member = staff.SingleOrDefault(m => m.Person.UserId == input.ResponsibleId) ?? throw Hidden();
        return await InScope(tenantId, customerId, true, async (scope, messages) =>
        {
            var message = await messages.SingleOrDefaultAsync(m => m.Id == messageId, ct) ?? throw Hidden();
            if (message.Private && member.Person.UserId != scope.ActorId) throw Hidden();
            var existing = await Assigned(scope, customerId).SingleOrDefaultAsync(t =>
                t.ActorId == scope.ActorId && t.RequestId == input.RequestId, ct);
            if (existing != null)
            {
                if (existing.MessageId != messageId || existing.ResponsibleMembership != member.MembershipId ||
                    existing.ResponsibleId != member.Person.UserId || existing.Due != input.Due ||
                    existing.Title != input.Title.Trim()) throw TaskConflict();
                var finished = await db.Set<FinishedTask>().AsNoTracking().SingleOrDefaultAsync(t =>
                    t.TenantId == tenantId && t.TaskId == existing.Id, ct);
                return Describe(existing, scope, finished?.CompletedAt, true);
            }
            var task = new AssignedTask(tenantId, Guid.CreateVersion7(), customerId, messageId, message.CompanyId,
                scope.ActorId, scope.MembershipId, member.Person.UserId, member.MembershipId, member.Person.Name,
                input.RequestId, input.Title.Trim(), input.Due, clock.GetUtcNow().UtcDateTime);
            db.Add(task);
            await db.SaveChangesAsync(ct);
            await db.Entry(task).ReloadAsync(ct);
            return Describe(task, scope, null, true);
        }, ct, "assign");
    }

    public Task<TaskPage> List(Guid tenantId, Guid customerId, bool completed, Guid? after, CancellationToken ct) =>
        InScope<TaskPage>(tenantId, customerId, false, async (scope, messages) =>
        {
            var rows = Assigned(scope, customerId).Where(t => db.Set<FinishedTask>()
                .Any(f => f.TenantId == tenantId && f.TaskId == t.Id) == completed);
            if (after is Guid cursor)
            {
                var last = await rows.SingleOrDefaultAsync(t => t.Id == cursor, ct) ?? throw TaskConflict();
                rows = rows.Where(t => t.Due > last.Due || (t.Due == last.Due && t.Id.CompareTo(last.Id) > 0));
            }
            var page = await rows.OrderBy(t => t.Due).ThenBy(t => t.Id).Take(26).Select(t => new
            {
                Task = t,
                Completed = db.Set<FinishedTask>().Where(f => f.TenantId == tenantId && f.TaskId == t.Id)
                    .Select(f => (DateTime?)f.CompletedAt).SingleOrDefault(),
                // A task is never a substitute for access to the original message.
                Visible = messages.Any(m => m.Id == t.MessageId)
            }).ToArrayAsync(ct);
            return new(page.Take(25).Select(t => Describe(t.Task, scope, t.Completed, t.Visible)).ToArray(),
                page.Length > 25 ? page[24].Task.Id : null);
        }, ct, "tasks");

    public Task<InternalTask> Finish(Guid tenantId, Guid customerId, Guid taskId, CancellationToken ct) =>
        InScope(tenantId, customerId, true, async (scope, messages) =>
        {
            var task = await Assigned(scope, customerId).SingleOrDefaultAsync(t => t.Id == taskId, ct)
                ?? throw Hidden();
            if (task.ResponsibleId != scope.ActorId || task.ResponsibleMembership != scope.MembershipId)
                throw new CustomerException(CustomerError.Forbidden);
            var finished = await db.Set<FinishedTask>().AsNoTracking()
                .SingleOrDefaultAsync(t => t.TenantId == tenantId && t.TaskId == task.Id, ct);
            if (finished == null)
            {
                finished = new(tenantId, task.Id, scope.ActorId, scope.MembershipId, clock.GetUtcNow().UtcDateTime);
                db.Add(finished);
                await db.SaveChangesAsync(ct);
                await db.Entry(finished).ReloadAsync(ct);
            }
            return Describe(task, scope, finished.CompletedAt, await messages.AnyAsync(m => m.Id == task.MessageId, ct));
        }, ct, "finish");
}
