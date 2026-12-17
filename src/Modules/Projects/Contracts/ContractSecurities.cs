using System.Text.Json.Serialization;

namespace CraftOS.Projects.Contracts.V1;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HoldInput(string? Amount, DateOnly From, DateOnly Until, string? Reference);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GuaranteeInput(string? Amount, DateOnly From, DateOnly Until,
    string? Issuer, string? Certificate, string? Custody, string? Wording);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReleaseHold(Guid HoldId, Guid? GuaranteeId, string? Reference);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Settlement(Guid HoldId, DateOnly On, string? Reference);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Receipt(string? Amount, DateOnly On, string? Reference);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReturnDeed(Guid GuaranteeId, string? Reference);

public sealed record GuaranteeDeed(Guid GuaranteeId, string Certificate, string Issuer, string Custody, string Wording,
    string Amount, string Currency, DateOnly From, DateOnly Until, string Digest, Guid RecordedBy, DateTime RecordedAt);
public sealed record SecurityNote(Guid ActorId, DateTime RecordedAt, string Reference);
public sealed record ContractRetention(Guid Id, string Amount, DateOnly From, DateOnly Until, SecurityNote Agreement,
    Guid? GuaranteeId = null, SecurityNote? Release = null, SecurityNote? Payout = null, DateOnly? PaidOn = null);
public sealed record ContractGuarantee(Guid Id, string Amount, DateOnly From, DateOnly Until, Guid RecordedBy,
    DateTime RecordedAt, Guid? HoldId = null, SecurityNote? Returned = null);
public sealed record ContractPayment(string Amount, DateOnly On, SecurityNote Receipt);
public sealed record ContractBalance(DateOnly Today, string Net, string Retained, string Collected, string Payable,
    string ReleasedUnpaid, ContractRetention[] Retentions, ContractGuarantee[] Guarantees, ContractPayment[] Payments);
