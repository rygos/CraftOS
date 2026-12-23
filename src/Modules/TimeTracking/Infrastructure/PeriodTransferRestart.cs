using System.Collections.Immutable;

namespace CraftOS.TimeTracking;

// Pure controlled restart; no role grant, database reservation or transfer.
// All state/access/witnesses originate from trusted current server-side reads
// under the exact original-recipient reservation/identity locks. A caller
// cannot submit a stale flag, a receipt result or another person's session.
internal sealed record TransferRestartIntent(PeriodTransferRequest Prior, Guid PriorReservationId,
    Guid RestartId, Guid ReplacementId, Guid ReplacementReservationId);

internal sealed record TransferReservation(Guid Id, PeriodTransferRequest Request, bool Consumed);

internal sealed record TransferRestartAccess(TransferRestartIntent For, PeriodTransferBasis CurrentBasis, TransferSide Side, TransferSigner Signer,
    bool IsCaller, bool PersonalSessionActive, bool MayRestart);

// Only proven terminal/elapsed credential or proven revoked/changed targeted
// authority is Stale; missing, malformed, incomplete or failed reads are
// Indeterminate, never a generic false/stale flag. A current signer is the
// exact historical account/person/member (no prior-voter impersonation).
internal enum TransferVoteEvidence { Current = 1, Stale, Indeterminate }
internal sealed record TransferVoteCurrent(PeriodTransferDecision Vote, TransferVoteEvidence Session,
    TransferVoteEvidence Authority, TransferSigner? CurrentSigner);

internal sealed record TransferRestartRecord(TransferRestartIntent Intent, PeriodTransferRequest Replacement,
    TransferSide Side, TransferSigner Signer, DateTime RecordedAt, bool ApplicantRevisionChanged,
    ImmutableArray<Guid> StaleVoteIds);

internal sealed record TransferRestartState(PeriodTransferState Current, PeriodTransferJournal PriorJournal,
    TransferReservation ActiveReservation, ImmutableArray<TransferVoteCurrent> Votes,
    TransferRestartRecord? ExistingRestart);

internal enum TransferRestartStatus { Denied, Invalid, BasisChanged, Terminal, Busy, NotStale, Restarted, Replay }

// Persist all three as one compare-and-set on the exact active, unconsumed
// old reservation, plus uniqueness of the new IDs. The old request/votes and
// restart event remain immutable; only that reservation changes ownership.
// On replay/NewTransition=null the adapter must not release anything again or
// reinitialize the replacement journal; it may already have fresh votes.
internal sealed record TransferRestartTransition(TransferReservation Release, TransferReservation Reserve,
    TransferRestartRecord Record, PeriodTransferJournal NewJournal);
internal sealed record TransferRestartResult(TransferRestartStatus Status,
    TransferRestartRecord? Record = null, TransferRestartTransition? NewTransition = null);

internal static class PeriodTransferRestart
{
    private static bool SamePerson(TransferWorkplace a, TransferWorkplace b) =>
        (a.TenantId, a.CompanyId, a.AccountId, a.MembershipId, a.EmployeeId) ==
        (b.TenantId, b.CompanyId, b.AccountId, b.MembershipId, b.EmployeeId);

    private static bool SamePair(PeriodTransferBasis prior, PeriodTransferBasis current) =>
        prior.Valid && current.Valid && prior.Original == current.Original && prior.Successor == current.Successor &&
        prior.Head == current.Head && SamePerson(prior.CurrentApplicant, current.CurrentApplicant) &&
        prior.CurrentApplicant.BranchId == current.CurrentApplicant.BranchId;

    private static bool Entitled(TransferRestartIntent intent, TransferRestartAccess? access) =>
        access is { IsCaller: true, PersonalSessionActive: true, MayRestart: true } &&
        access.For == intent && Enum.IsDefined(access.Side) && access.Signer.Valid && intent.Prior is { Valid: true } &&
        (access.Signer.Workplace.TenantId, access.Signer.Workplace.CompanyId, access.Signer.Workplace.BranchId) ==
        (intent.Prior.Basis.Original.Delivery.TenantId, intent.Prior.Basis.Original.Delivery.CompanyId,
            access.Side == TransferSide.Original ? intent.Prior.Basis.Original.Delivery.BranchId :
                intent.Prior.Basis.Successor.Delivery.BranchId) &&
        access.Signer.Workplace.DifferentPerson(intent.Prior.Basis.CurrentApplicant);

    private static bool Reserved(PeriodTransferRequest prior, Guid id) => id == Guid.Empty || id == prior.Id ||
        id == prior.Basis.Original.Delivery.PeriodId || id == prior.Basis.Successor.Delivery.PeriodId ||
        id == prior.Basis.Original.ApprovalRequestId || id == prior.Basis.Successor.ApprovalRequestId ||
        id == prior.Basis.Head?.ReceiptId || id == prior.Basis.Head?.PeriodId || id == prior.Basis.Original.SeriesId;

    private static bool WellFormed(TransferRestartIntent intent)
    {
        var ids = new[] { intent.PriorReservationId, intent.RestartId, intent.ReplacementId, intent.ReplacementReservationId };
        return ids.Distinct().Count() == ids.Length && ids.All(id => !Reserved(intent.Prior, id));
    }

    private static bool Determinate(TransferVoteEvidence value) =>
        value is TransferVoteEvidence.Current or TransferVoteEvidence.Stale;

    private static bool ValidWitness(TransferVoteCurrent witness)
    {
        if (!Determinate(witness.Session) || !Determinate(witness.Authority)) return false;
        if (witness.CurrentSigner is not { } current)
            return witness.Session == TransferVoteEvidence.Stale;
        var prior = witness.Vote.Signer;
        return current.Valid && SamePerson(current.Workplace, prior.Workplace) &&
            current.PermissionRevision >= prior.PermissionRevision &&
            (witness.Session != TransferVoteEvidence.Current || current.SessionId == prior.SessionId) &&
            (witness.Authority != TransferVoteEvidence.Current || current.Workplace.BranchId == prior.Workplace.BranchId);
    }

    private static bool ValidWitnesses(TransferRestartState state) =>
        !state.Votes.IsDefault && state.Votes.Length == state.PriorJournal.Decisions.Length &&
        state.Votes.All(w => w is not null && state.PriorJournal.Decisions.Contains(w.Vote) && ValidWitness(w)) &&
        state.Votes.DistinctBy(w => w.Vote.Id).Count() == state.Votes.Length;

    internal static TransferRestartResult Restart(TransferRestartIntent intent, TransferRestartState? state,
        TransferRestartAccess? access, DateTime serverNow)
    {
        if (!Entitled(intent, access)) return new(TransferRestartStatus.Denied);
        var prior = intent.Prior;
        if (state is null || state.Current?.Basis is null || state.ActiveReservation is null || !WellFormed(intent) ||
            !PeriodResponsibilityTransfer.ValidHistoricalJournal(prior, state.PriorJournal, serverNow) ||
            !state.PriorJournal.KnownIds.Contains(intent.PriorReservationId) ||
            state.PriorJournal.Decisions.Any(d => new[] { intent.PriorReservationId, intent.RestartId,
                intent.ReplacementId, intent.ReplacementReservationId }.Contains(d.Id)) || !ValidWitnesses(state))
            return new(TransferRestartStatus.Invalid);
        if (access!.CurrentBasis != state.Current.Basis) return new(TransferRestartStatus.Denied);

        // A refusal is terminal, not a stale handover. Never reopen an
        // already authorized or received item; that belongs to the existing
        // exact receipt reconciliation path, not to this transition.
        if (state.PriorJournal.Authorization is not null || state.PriorJournal.CompetingAuthorization ||
            state.PriorJournal.Decisions.Any(d => d.Vote == TransferVote.Reject) ||
            !state.Current.OriginalUnreceived || !state.Current.SuccessorUnreceived || state.ActiveReservation.Consumed)
            return new(TransferRestartStatus.Terminal);
        if (!SamePair(prior.Basis, state.Current.Basis)) return new(TransferRestartStatus.BasisChanged);
        if (!state.Current.Ready) return new(TransferRestartStatus.Busy);

        var ids = state.PriorJournal.KnownIds;
        if (state.ExistingRestart is { } existing)
        {
            // Lost reply: re-read exact recorded transition and current
            // replacement reservation. No release, no second event or vote
            // ledger creation. A later/replaced reservation is not reopened.
            if (existing.Intent != intent || existing.Side != access!.Side || existing.Signer != access.Signer ||
                existing.RecordedAt.Kind != DateTimeKind.Utc || existing.RecordedAt < prior.RequestedAt ||
                existing.RecordedAt > serverNow || existing.Replacement is null || existing.Replacement.RequestedAt != existing.RecordedAt ||
                !existing.Replacement.Valid || existing.Replacement.Id != intent.ReplacementId ||
                existing.Replacement.Basis != state.Current.Basis ||
                existing.ApplicantRevisionChanged != (prior.Basis.CurrentApplicant.WorkplaceStamp !=
                    existing.Replacement.Basis.CurrentApplicant.WorkplaceStamp) ||
                existing.StaleVoteIds.IsDefault || (!existing.ApplicantRevisionChanged && existing.StaleVoteIds.IsEmpty) ||
                !existing.StaleVoteIds.SequenceEqual(existing.StaleVoteIds.Distinct().Order()) ||
                existing.StaleVoteIds.Any(id => !state.PriorJournal.Decisions.Any(d => d.Id == id)) ||
                !ids.Contains(intent.RestartId) || !ids.Contains(intent.ReplacementId) ||
                !ids.Contains(intent.ReplacementReservationId) || state.ActiveReservation !=
                    new TransferReservation(intent.ReplacementReservationId, existing.Replacement, false))
                return new(TransferRestartStatus.Busy);
            return new(TransferRestartStatus.Replay, existing);
        }

        if (state.ActiveReservation != new TransferReservation(intent.PriorReservationId, prior, false) ||
            ids.Contains(intent.RestartId) || ids.Contains(intent.ReplacementId) || ids.Contains(intent.ReplacementReservationId))
            return new(TransferRestartStatus.Busy);
        // Immutable delivery/address/head are unchanged. The only permitted
        // stale basis is the current applicant workplace revision or an
        // actual previously recorded approval whose identity/session/right
        // is no longer current. An old request alone is not stale proof.
        var applicantChanged = prior.Basis.CurrentApplicant.WorkplaceStamp != state.Current.Basis.CurrentApplicant.WorkplaceStamp;
        var staleVotes = state.Votes.Where(w => w.Session == TransferVoteEvidence.Stale ||
            w.Authority == TransferVoteEvidence.Stale || w.CurrentSigner is { } signer && signer != w.Vote.Signer)
            .Select(w => w.Vote.Id).Order().ToImmutableArray();
        if (!applicantChanged && staleVotes.IsEmpty) return new(TransferRestartStatus.NotStale);

        var replacement = new PeriodTransferRequest(intent.ReplacementId, state.Current.Basis, serverNow);
        if (!replacement.Valid) return new(TransferRestartStatus.Invalid);
        var record = new TransferRestartRecord(intent, replacement, access!.Side, access.Signer, serverNow, applicantChanged, staleVotes);
        var reserve = new TransferReservation(intent.ReplacementReservationId, replacement, false);
        var freshJournal = new PeriodTransferJournal(replacement, [], null,
            ids.Union([intent.RestartId, intent.ReplacementId, intent.ReplacementReservationId]), false);
        return new(TransferRestartStatus.Restarted, record,
            new TransferRestartTransition(state.ActiveReservation, reserve, record, freshJournal));
    }
}
