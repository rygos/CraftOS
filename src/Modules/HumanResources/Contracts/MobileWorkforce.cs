namespace CraftOS.HumanResources.Contracts.V1;

// Internal only. The caller holds the shared personnel lock through the scheduling operation.
public sealed record MobileWorker(Guid EmployeeId, long Revision, Guid MembershipId, Guid BranchId, Guid? TeamId);

public interface IMobileWorkforce
{
    Task<MobileWorker> Own(Guid tenant, Guid company, CancellationToken ct);
    Task<MobileWorker?> ForDispatch(Guid tenant, Guid company, Guid branch, Guid? employee, Guid? lead,
        Guid? team, CancellationToken ct);
}
