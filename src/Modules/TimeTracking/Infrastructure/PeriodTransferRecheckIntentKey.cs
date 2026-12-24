using System.Security.Cryptography;
using System.Text.Json;

namespace CraftOS.TimeTracking;

// The future adapter must derive this state from the exact committed prior
// vote and its actual proof receipt/attempt. Missing database access is NOT
// evidence of Pending, Busy or Confirmed. None of these is a stale status.
internal enum TransferProofRecheckState { Indeterminate, Pending, Busy, Confirmed }
internal enum TransferProofRecheckReplay { Denied, Pending, Busy, AlreadyConfirmed }

internal sealed record TransferProofRecheckAccess(PeriodTransferRequest For, TransferSide Side,
    TransferSigner Signer, bool IsCaller, bool PersonalSessionActive, bool MayRecheck,
    TransferVoteWorkplaceHead? Head, bool AuthoritativeUnique);

// One exact prior vote, one explicitly targeted other participant, no new
// vote, no receipt or authority. No raw session or generation identifier
// leaves the separate Identity-protected current-actor witness.
internal sealed record TransferRecheckIntentPurpose(Guid TenantId, Guid CompanyId, Guid RequestId,
    PeriodRecipient Recipient, Guid IntentId, Guid PriorVoteId, TransferSide PriorSide,
    Guid PriorAccountId, Guid PriorMembershipId, Guid PriorEmployeeId, Guid PriorBranchId,
    string PriorPurposeKey, string PriorWitnessKey, string BasisKey, TransferSide ActorSide,
    Guid ActorAccountId, Guid ActorMembershipId, Guid ActorEmployeeId, Guid ActorBranchId,
    Guid? ActorTeamId, long ActorWorkplaceRevision, string ActorWorkplaceKey,
    long ActorPermissionRevision, long RequestedAtUtcTicks)
{
    internal bool Valid => TenantId != Guid.Empty && CompanyId != Guid.Empty &&
        RequestId != Guid.Empty && IntentId != Guid.Empty && PriorVoteId != Guid.Empty &&
        IntentId != RequestId && IntentId != PriorVoteId && RequestId != PriorVoteId &&
        Recipient is PeriodRecipient.Payroll or PeriodRecipient.Projects &&
        Enum.IsDefined(PriorSide) && Enum.IsDefined(ActorSide) && PriorSide != ActorSide &&
        PriorAccountId != Guid.Empty && PriorMembershipId != Guid.Empty &&
        PriorEmployeeId != Guid.Empty && PriorBranchId != Guid.Empty &&
        ActorAccountId != Guid.Empty && ActorMembershipId != Guid.Empty &&
        ActorEmployeeId != Guid.Empty && ActorBranchId != Guid.Empty &&
        ActorAccountId != PriorAccountId && ActorMembershipId != PriorMembershipId &&
        ActorEmployeeId != PriorEmployeeId && ActorBranchId != PriorBranchId &&
        ActorTeamId != Guid.Empty && ActorWorkplaceRevision > 0 && ActorPermissionRevision > 0 &&
        RequestedAtUtcTicks >= DateTime.MinValue.Ticks && RequestedAtUtcTicks <= DateTime.MaxValue.Ticks &&
        PeriodResponsibilityTransfer.Digest(PriorPurposeKey) && PeriodResponsibilityTransfer.Digest(PriorWitnessKey) &&
        PeriodResponsibilityTransfer.Digest(BasisKey) && PeriodResponsibilityTransfer.Digest(ActorWorkplaceKey);
}

internal sealed record TransferRecheckIntentKey(TransferRecheckIntentPurpose Purpose, string ActorProtectedWitnessKey)
{
    internal bool CountsForAuthorization => false;
}

internal static class PeriodTransferRecheckIntentKey
{
    private static bool KnownPrior(PeriodTransferJournal? journal, PeriodTransferDecision? prior,
        DateTime serverNow) =>
        prior is { Request: { Valid: true } request } &&
        journal is { Authorization: null, CompetingAuthorization: false } &&
        PeriodResponsibilityTransfer.ValidHistoricalJournal(request, journal, serverNow) &&
        journal.Decisions.Contains(prior);

    // Reconstruction is only of immutable intended material. The actual
    // prior proof state, journal, current caller, right, and live session
    // must come from the trusted future adapter, not an HTTP request body.
    private static TransferRecheckIntentPurpose? Build(Guid intentId, PeriodTransferDecision? prior,
        TransferVoteProofKey? pendingKey, TransferProofRecheckAccess? access, long requestedTicks, DateTime serverNow)
    {
        if (prior is null || pendingKey is null ||
            access is not { IsCaller: true, PersonalSessionActive: true, MayRecheck: true, AuthoritativeUnique: true } ||
            access.Head is not { StructurallyValid: true, Active: true } head ||
            !PeriodTransferVoteProofKey.MatchesHistoricalDecision(pendingKey.Purpose, prior, serverNow) ||
            !PeriodResponsibilityTransfer.Digest(pendingKey.ProtectedWitnessKey) ||
            PeriodTransferVoteProofKey.PurposeKey(pendingKey.Purpose) is not string priorPurposeKey ||
            !access.Signer.Valid || !Enum.IsDefined(access.Side) || access.Side == prior.Side ||
            access.For != prior.Request || serverNow.Kind != DateTimeKind.Utc ||
            requestedTicks < prior.DecidedAt.Ticks || requestedTicks > serverNow.Ticks)
            return null;

        var request = prior.Request;
        var basis = request.Basis;
        if (intentId == Guid.Empty || intentId == request.Id || intentId == prior.Id ||
            intentId == basis.Original.Delivery.PeriodId || intentId == basis.Successor.Delivery.PeriodId ||
            intentId == basis.Original.ApprovalRequestId || intentId == basis.Successor.ApprovalRequestId ||
            intentId == basis.Head?.ReceiptId)
            return null;

        var caller = access.Signer.Workplace;
        var old = prior.Signer.Workplace;
        var side = access.Side == TransferSide.Original ? basis.Original.Delivery : basis.Successor.Delivery;
        if ((caller.TenantId, caller.CompanyId, caller.BranchId) !=
            (side.TenantId, side.CompanyId, side.BranchId) ||
            !caller.DifferentPerson(old) || !caller.DifferentPerson(basis.CurrentApplicant) ||
            access.Signer.SessionId == prior.Signer.SessionId ||
            (head.TenantId, head.CompanyId, head.EmployeeId, head.MembershipId, head.BranchId) !=
            (caller.TenantId, caller.CompanyId, caller.EmployeeId, (Guid?)caller.MembershipId, (Guid?)caller.BranchId) ||
            head.Stamp() != caller.WorkplaceStamp)
            return null;

        var purpose = new TransferRecheckIntentPurpose(caller.TenantId, caller.CompanyId, request.Id,
            basis.Original.Delivery.Recipient, intentId, prior.Id, prior.Side,
            old.AccountId, old.MembershipId, old.EmployeeId, old.BranchId, priorPurposeKey,
            pendingKey.ProtectedWitnessKey, pendingKey.Purpose.BasisKey, access.Side, caller.AccountId,
            caller.MembershipId, caller.EmployeeId, caller.BranchId, head.TeamId, head.Revision,
            caller.WorkplaceStamp, access.Signer.PermissionRevision, requestedTicks);
        return purpose.Valid ? purpose : null;
    }

    internal static TransferRecheckIntentPurpose? Prepare(Guid intentId, PeriodTransferDecision? prior,
        TransferVoteProofKey? pendingKey, TransferProofRecheckState state, PeriodTransferJournal? journal,
        TransferProofRecheckAccess? access, DateTime serverNow)
    {
        if (state != TransferProofRecheckState.Pending || !KnownPrior(journal, prior, serverNow) ||
            journal!.KnownIds.Contains(intentId))
            return null;
        return Build(intentId, prior, pendingKey, access, serverNow.Ticks, serverNow);
    }

    internal static TransferRecheckIntentKey? Bind(Guid intentId, PeriodTransferDecision? prior,
        TransferVoteProofKey? pendingKey, TransferProofRecheckState state, PeriodTransferJournal? journal,
        TransferProofRecheckAccess? access, string? actorProtectedWitness, DateTime serverNow)
    {
        var key = PeriodTransferVoteProofKey.ProtectedKey(actorProtectedWitness);
        if (key is null || key == pendingKey?.ProtectedWitnessKey) return null;
        var purpose = Prepare(intentId, prior, pendingKey, state, journal, access, serverNow);
        return purpose is null ? null : new(purpose, key);
    }

    // The independently verified live actor session must still be exactly
    // the one bound to the existing protected intent, not just a newly
    // authenticated session of the same actor. This comparison never
    // verifies a credential itself or mints another witness. Confirmed and
    // Busy replay permit only the same neutral result, not a fresh lookup.
    internal static TransferProofRecheckReplay Replay(TransferRecheckIntentKey? existing,
        PeriodTransferDecision? prior, TransferVoteProofKey? priorKey, TransferProofRecheckState state,
        PeriodTransferJournal? journal, TransferProofRecheckAccess? access,
        bool exactBoundActorSessionVerified, DateTime serverNow)
    {
        if (!exactBoundActorSessionVerified || existing is not { Purpose.Valid: true } ||
            !PeriodResponsibilityTransfer.Digest(existing.ActorProtectedWitnessKey) ||
            existing.ActorProtectedWitnessKey == existing.Purpose.PriorWitnessKey ||
            !KnownPrior(journal, prior, serverNow) || !journal!.KnownIds.Contains(existing.Purpose.IntentId) ||
            Build(existing.Purpose.IntentId, prior, priorKey, access, existing.Purpose.RequestedAtUtcTicks,
                serverNow) != existing.Purpose)
            return TransferProofRecheckReplay.Denied;
        return state switch
        {
            TransferProofRecheckState.Pending => TransferProofRecheckReplay.Pending,
            TransferProofRecheckState.Busy => TransferProofRecheckReplay.Busy,
            TransferProofRecheckState.Confirmed => TransferProofRecheckReplay.AlreadyConfirmed,
            _ => TransferProofRecheckReplay.Denied
        };
    }

    // Explicit, invariant ordered compact UTF-8 bytes. The domain separator
    // differs from vote purpose, and no existing vote key can serve as a
    // recheck authorization. The future Identity codec must also use its own
    // separate protected recheck purpose.
    internal static string? PurposeKey(TransferRecheckIntentPurpose? purpose)
    {
        if (purpose is not { Valid: true } p) return null;
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            writer.WriteStringValue("CraftOS.TimeTracking.TransferProofRecheckPurpose.v1");
            writer.WriteStringValue(p.TenantId);
            writer.WriteStringValue(p.CompanyId);
            writer.WriteStringValue(p.RequestId);
            writer.WriteNumberValue((int)p.Recipient);
            writer.WriteStringValue(p.IntentId);
            writer.WriteStringValue(p.PriorVoteId);
            writer.WriteNumberValue((int)p.PriorSide);
            writer.WriteStringValue(p.PriorAccountId);
            writer.WriteStringValue(p.PriorMembershipId);
            writer.WriteStringValue(p.PriorEmployeeId);
            writer.WriteStringValue(p.PriorBranchId);
            writer.WriteStringValue(p.PriorPurposeKey);
            writer.WriteStringValue(p.PriorWitnessKey);
            writer.WriteStringValue(p.BasisKey);
            writer.WriteNumberValue((int)p.ActorSide);
            writer.WriteStringValue(p.ActorAccountId);
            writer.WriteStringValue(p.ActorMembershipId);
            writer.WriteStringValue(p.ActorEmployeeId);
            writer.WriteStringValue(p.ActorBranchId);
            if (p.ActorTeamId is Guid team) writer.WriteStringValue(team); else writer.WriteNullValue();
            writer.WriteNumberValue(p.ActorWorkplaceRevision);
            writer.WriteStringValue(p.ActorWorkplaceKey);
            writer.WriteNumberValue(p.ActorPermissionRevision);
            writer.WriteNumberValue(p.RequestedAtUtcTicks);
            writer.WriteEndArray();
            writer.Flush();
        }
        return Convert.ToHexString(SHA256.HashData(buffer.ToArray()));
    }
}
