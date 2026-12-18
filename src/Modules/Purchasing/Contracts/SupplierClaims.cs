using System.Text.Json.Serialization;

namespace CraftOS.Purchasing.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenClaim(Guid RequestId, string? Quantity, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ShipClaim(string? Reference);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeClaim(Guid RequestId, long Revision, string? Action, string? Reason,
    string? Reference = null, string? Net = null);

public sealed record ClaimRights(bool Edit, bool Return, bool Credit, bool Approve);
public sealed record ReturnProof(string Reference, long? Sequence, Guid Actor, DateTime RecordedAt);
public sealed record ClaimEvent(long Revision, string Action, string Reason, string? Reference, string? Net,
    Guid Actor, DateTime RecordedAt);
public sealed record ClaimItem(Guid Id, string Quantity, string Reason, Guid Actor, DateTime RecordedAt,
    string Status, ReturnProof? Dispatch, bool CanReview, ClaimEvent[] History);
public sealed record ClaimSheet(Guid ReceiptId, string Received, string Open, string Returned, string Available,
    bool Stocked, ClaimRights Rights, ClaimItem[] Items);

public interface ISupplierClaims
{
    Task<ClaimSheet> Claims(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId, CancellationToken ct);
    Task<ClaimSheet> OpenComplaint(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId,
        OpenClaim input, CancellationToken ct);
    Task<ClaimSheet> Dispatch(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId, Guid claimId,
        ShipClaim input, CancellationToken ct);
    Task<ClaimSheet> RecordDecision(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId, Guid claimId,
        ChangeClaim input, CancellationToken ct);
}
