using System.Text.Json.Serialization;

namespace CraftOS.Projects.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ContractPosition(string Name, string Quantity, string Unit, string Net);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EstablishContract(string? Reference, DateOnly Delivery, ContractPosition[]? Lines,
    [property: JsonRequired] bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ProposeChange(Guid BaseId, string? Title, string? Reason, DateOnly Delivery,
    ContractPosition[]? Lines);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReleaseChange(Guid ChangeId, Guid GrantId, Guid UserId, string? Digest,
    [property: JsonRequired] bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WithdrawChange(Guid ChangeId, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DecideChange(Guid ChangeId, string? Digest, string? Name, string? Comment,
    [property: JsonRequired] bool Accepted, [property: JsonRequired] bool Confirmed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ContractAction([property: JsonRequired] long Revision, EstablishContract? Base = null,
    ProposeChange? Draft = null, ReleaseChange? Send = null, WithdrawChange? Withdraw = null,
    HoldInput? Hold = null, GuaranteeInput? Guarantee = null, ReleaseHold? Release = null,
    Settlement? Payout = null, Receipt? Receipt = null, ReturnDeed? Return = null);

public sealed record AgreedWork(ContractPosition[] Lines, string Currency, string Net, DateOnly Delivery);
public sealed record ContractVersion(Guid Id, int Number, Guid? PreviousId, string Reference, AgreedWork Work,
    DateTime OccurredAt, Guid ActorId, Guid? ChangeId);
public sealed record ChangeSheet(Guid Id, int Number, string OrderNumber, string OrderTitle, string Company,
    string Title, string Reason, int BaseNumber, AgreedWork Previous, AgreedWork Proposed, string Difference,
    int Days);
public sealed record ChangeAnswer(Guid ChangeId, string Digest, bool Accepted, string Name, string? Comment,
    DateTime AnsweredAt);
public sealed record ChangeNotice(ChangeSheet Sheet, string Digest, DateTime SentAt, string Status, ChangeAnswer? Answer,
    DateTime? WithdrawnAt);
public sealed record CustomerChanges(ChangeNotice[] Items);
public sealed record ChangeRecord(ChangeSheet Sheet, Guid BaseId, string Digest, Guid PreparedBy, DateTime PreparedAt,
    string Status, Guid? GrantId = null, Guid? RecipientId = null, Guid? SentBy = null, DateTime? SentAt = null,
    ChangeAnswer? Answer = null, Guid? WithdrawnBy = null, DateTime? WithdrawnAt = null, string? WithdrawReason = null);
public sealed record ContractAccess(bool Edit, bool Send, bool Securities, bool Manage, bool Deeds,
    bool Release, bool Pay);
public sealed record ContractFile(OrderEntry Order, long Revision, ContractAccess Rights, ContractVersion[] Versions,
    ChangeRecord[] Changes, ContractBalance? Balance);

public interface IOrderContracts
{
    Task<ContractFile> Contract(Guid tenantId, Guid customerId, Guid orderId, CancellationToken ct);
    Task<ContractFile> Change(Guid tenantId, Guid customerId, Guid orderId, ContractAction input, CancellationToken ct);
    Task<GuaranteeDeed> Deed(Guid tenantId, Guid customerId, Guid orderId, Guid guaranteeId, CancellationToken ct);
    Task<CustomerChanges> Notices(Guid tenantId, Guid grantId, CancellationToken ct);
    Task<ChangeAnswer> Decide(Guid tenantId, Guid grantId, DecideChange input, CancellationToken ct);
}

// Implemented by CustomerPortal. Keep the grant active for the whole operation, including the decision.
public sealed record ContractParty(Guid TenantId, Guid CustomerId, Guid CompanyId, Guid OrderId, Guid GrantId, Guid UserId);
public interface IContractGrants
{
    Task<T> ForRecipient<T>(ContractParty target, Guid actor, Func<Task<T>> action, CancellationToken ct);
    Task<T> ForSession<T>(Guid tenantId, Guid grantId, Func<ContractParty, Task<T>> action, CancellationToken ct);
}
