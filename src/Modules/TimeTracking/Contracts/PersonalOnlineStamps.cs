using System.Text.Json.Serialization;

namespace CraftOS.TimeTracking.Contracts.V1;

// Inert typed contract for future personal online admission. Never accept
// actor, employee, branch, session, timestamps, location or card evidence here.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PostPersonalOnlineStamp(Guid CaseId, Guid EventId, string? Action,
    Guid DeviceId, long DeviceRevision);

public sealed record PersonalOnlineStampReceipt(Guid CaseId, Guid EventId, string Action,
    DateTimeOffset At, bool Created);
