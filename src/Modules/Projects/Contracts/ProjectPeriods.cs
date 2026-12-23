namespace CraftOS.Projects.Contracts.V1;

// No employee, customer, pay, time-of-day or break data cross this boundary.
public sealed record ProjectPeriodLine(Guid AllocationId, Guid ProjectId, long ProjectRevision, Guid OrderId,
    Guid TaskId, bool Billable, long Ticks);
public sealed record ProjectPeriod(Guid Id, Guid SeriesId, string Month, long Version, Guid? PreviousId,
    IReadOnlyList<ProjectPeriodLine> Lines);
public sealed record ProjectPeriodReceipt(Guid Id, Guid PeriodId, DateTime ReceivedAt, bool Current);

public interface IProjectPeriods
{
    Task Check(Guid tenant, Guid company, Guid branch, ProjectPeriod period, CancellationToken ct);
    Task<ProjectPeriodReceipt> Receive(Guid tenant, Guid company, Guid branch, ProjectPeriod period, CancellationToken ct);
}

public interface IProjectPeriodScope
{
    Task CheckSession(CancellationToken ct);

    // Consume a single host-verified branch authorization. The project module
    // has no employee directory lookup and receives no applicant identifiers.
    bool Take(Guid tenant, Guid company, Guid branch, Guid actor, Guid period);
}
