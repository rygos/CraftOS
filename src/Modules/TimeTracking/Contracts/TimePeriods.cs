using System.Text.Json.Serialization;

namespace CraftOS.TimeTracking.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SubmitPeriod(Guid RequestId, string? Preview);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DecidePeriod(Guid RequestId, [property: JsonRequired] bool Approved);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WithdrawPeriod(Guid RequestId);

public sealed record PeriodReceipt(Guid Id, long Version);
public sealed record PeriodResult(PeriodReceipt Receipt, bool Created);

// Only actual time reaches the two views. No employee directory, correction reasons,
// allocation references or project information belong in these contracts.
public sealed record PeriodDurations(string Work, string Travel, string Break, string Gaps);
public sealed record PeriodReport(PeriodDurations TotalsTicks, RecordedInterval[] Intervals);
public sealed record SubmittedPeriod(Guid Id, string Month, long Version, Guid? PreviousId,
    DateTime SubmittedAt, PeriodReport Report, bool Stale);
public sealed record PeriodEntry(SubmittedPeriod Submission, DecisionView? Decision, DateTime? WithdrawnAt,
    bool CanWithdraw);
public sealed record OwnPeriod(string Month, PeriodReport Current, string? Blocked, string? Preview, PeriodEntry[] Items);
public sealed record PeriodQueue(SubmittedPeriod[] Items, Guid? Next, bool CanDecide);

public interface ITimePeriods
{
    Task<OwnPeriod> Read(Guid tenant, Guid company, string month, CancellationToken ct);
    Task<PeriodResult> Submit(Guid tenant, Guid company, string month, SubmitPeriod input, CancellationToken ct);
    Task<PeriodResult> Withdraw(Guid tenant, Guid company, Guid id, WithdrawPeriod input, CancellationToken ct);
    Task<PeriodQueue> Queue(Guid tenant, Guid company, Guid? after, CancellationToken ct);
    Task<DecisionResult> Decide(Guid tenant, Guid company, Guid id, DecidePeriod input, CancellationToken ct);
}
