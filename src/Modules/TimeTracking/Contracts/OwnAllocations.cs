using System.Text.Json.Serialization;

namespace CraftOS.TimeTracking.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AllocateTime(Guid RequestId, Guid CustomerId, Guid ProjectId, long ProjectRevision,
    Guid TaskId, string? Start, string? End, [property: JsonRequired] bool Billable);

public sealed record ActivityChoice(Guid TaskId, string Title, Guid PackageId, string Package,
    Guid OrderId, string OrderNumber, Guid SiteId, string Site);
public sealed record ActivityChoices(long ProjectRevision, ActivityChoice[] Items);

public sealed record AllocatedTime(Guid Id, Guid TimesheetId, Guid CustomerId, Guid ProjectId,
    string ProjectNumber, string ProjectName, long ProjectRevision, ActivityChoice Activity,
    DateTime Start, DateTime End, bool Billable, string DurationTicks);
public sealed record AllocationReceipt(Guid Id, Guid TimesheetId);
public sealed record AllocationResult(AllocationReceipt Receipt, bool Created);
public sealed record AllocationTotals(string Assigned, string Billable, string NonBillable);
public sealed record AllocationGroup(Guid Id, string Label, AllocationTotals TotalsTicks);
public sealed record OwnAllocationPage(bool CanAllocate, string WorkTicks, AllocationTotals TotalsTicks,
    AllocationGroup[] Projects, AllocationGroup[] Orders, AllocationGroup[] Tasks, AllocatedTime[] Items);

public interface IOwnAllocations
{
    Task<ActivityChoices> Choices(Guid tenant, Guid company, Guid sheet, Guid customer, Guid project, CancellationToken ct);
    Task<AllocationResult> Allocate(Guid tenant, Guid company, Guid sheet, AllocateTime input, CancellationToken ct);
    Task<OwnAllocationPage> Allocations(Guid tenant, Guid company, Guid sheet, CancellationToken ct);
}

// Internal port. Keep the checked project revision and site access stable through the write.
public sealed record TimeActivity(ActivityChoice Choice, bool Open);
public sealed record TimeProject(Guid CustomerId, Guid Id, string Number, string Name, long Revision,
    TimeActivity[] Activities);

public interface ITimeProjects
{
    Task<T> WithProject<T>(Guid tenant, Guid company, Guid customer, Guid project,
        Func<TimeProject, Task<T>> action, CancellationToken ct);
}
