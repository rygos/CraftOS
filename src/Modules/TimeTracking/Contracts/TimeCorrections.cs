using System.Text.Json.Serialization;

namespace CraftOS.TimeTracking.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RequestCorrection(Guid RequestId, [property: JsonRequired] long BaseVersion,
    string? End, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DecideCorrection(Guid RequestId, [property: JsonRequired] bool Approved);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WithdrawCorrection(Guid RequestId);

public sealed record CorrectionReceipt(Guid Id);
public sealed record CorrectionResult(CorrectionReceipt Receipt, bool Created);
public sealed record DecisionReceipt(Guid Id, bool Approved);
public sealed record DecisionResult(DecisionReceipt Receipt, bool Created);

public sealed record ProposedCorrection(Guid Id, long BaseVersion, DateTime Start, DateTime PreviousEnd,
    DateTime ProposedEnd, string Reason, DateTime RequestedAt);
public sealed record DecisionView(bool Approved, DateTime DecidedAt);
public sealed record CorrectionEntry(ProposedCorrection Request, DecisionView? Decision,
    DateTime? WithdrawnAt, bool CanWithdraw);
public sealed record CorrectionHistory(OwnTimesheet Original, OwnTimesheet Effective, long Version,
    DateTime? WorkStart, DateTime? WorkEnd, bool CanRequest, CorrectionEntry[] Items);
public sealed record CorrectionQueue(ProposedCorrection[] Items, Guid? Next, bool CanDecide);

public interface ITimeCorrections
{
    Task<CorrectionHistory> History(Guid tenant, Guid company, Guid sheet, CancellationToken ct);
    Task<CorrectionResult> Request(Guid tenant, Guid company, Guid sheet, RequestCorrection input, CancellationToken ct);
    Task<CorrectionResult> Withdraw(Guid tenant, Guid company, Guid sheet, Guid id, WithdrawCorrection input,
        CancellationToken ct);
    Task<CorrectionQueue> Queue(Guid tenant, Guid company, Guid? after, CancellationToken ct);
    Task<DecisionResult> Decide(Guid tenant, Guid company, Guid id, DecideCorrection input, CancellationToken ct);
}

// Host port. Only a currently active, uniquely bound employee of this company can match.
public interface ICorrectionScope
{
    Task<Guid?> Branch(Guid tenant, Guid company, Guid employee, Guid user, Guid membership, CancellationToken ct);
}
