using System.Text.Json.Serialization;

namespace CraftOS.TimeTracking.Contracts.V1;

// A day-specific reference identifies the authorized subject without sending a staff directory.
public sealed record ReviewWarning(string Subject, WorkWarning Warning);
public sealed record WorkWarningPage(ReviewWarning[] Items, string? Next, bool CanAcknowledge);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AcknowledgeWarning(Guid RequestId, string? Subject, string? Reference);
public sealed record WarningReceipt(string Reference, bool Acknowledged);
public sealed record WarningResult(WarningReceipt Receipt, bool Created);

public interface IWorkWarnings
{
    Task<WorkWarningPage> Read(Guid tenant, Guid company, DateOnly day, string? after, CancellationToken ct);
    Task<WarningResult> Acknowledge(Guid tenant, Guid company, DateOnly day, AcknowledgeWarning input,
        CancellationToken ct);
}

// Company membership is held by the tenant lock. Check account status separately after waiting.
public interface IWarningAccounts
{
    Task<IReadOnlyDictionary<Guid, Guid>> Members(Guid tenant, Guid company, Guid[] memberships, CancellationToken ct);
    Task<bool> Enabled(Guid user, CancellationToken ct);
}
