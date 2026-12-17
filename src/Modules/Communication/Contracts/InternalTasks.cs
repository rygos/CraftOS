using System.Text.Json.Serialization;

namespace CraftOS.Communication.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AssignTask(Guid RequestId, Guid ResponsibleId, string? Title, DateOnly Due);

public sealed record TaskPerson(Guid UserId, string Name);
public sealed record TaskMember(TaskPerson Person, Guid MembershipId);
public sealed record InternalTask(Guid Id, string Title, DateOnly Due, TaskPerson Responsible, DateTime CreatedAt,
    DateTime? CompletedAt, Guid? MessageId, bool CanFinish);
public sealed record TaskPage(InternalTask[] Items, Guid? Next);

public interface ITaskDirectory
{
    Task<TaskMember[]> Available(Guid tenantId, Guid? companyId, CancellationToken ct);
}

public interface IInternalTasks
{
    Task<TaskPerson[]> People(Guid tenantId, Guid customerId, Guid messageId, CancellationToken ct);
    Task<InternalTask> Assign(Guid tenantId, Guid customerId, Guid messageId, AssignTask input, CancellationToken ct);
    Task<TaskPage> List(Guid tenantId, Guid customerId, bool completed, Guid? after, CancellationToken ct);
    Task<InternalTask> Finish(Guid tenantId, Guid customerId, Guid taskId, CancellationToken ct);
}
