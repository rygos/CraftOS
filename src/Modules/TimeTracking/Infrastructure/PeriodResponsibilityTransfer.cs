using System.Collections.Immutable;
using System.Globalization;
using CraftOS.Context;

namespace CraftOS.TimeTracking;

// Internal, pure two-branch admission model. All delivery/projection/approval,
// identity, authorization and journal snapshots are TRUSTED server-side reads.
// No source payload, role grant, branch assignment or actual delivery changes.
internal readonly record struct TransferWorkplace(Guid TenantId, Guid CompanyId, Guid BranchId,
    Guid AccountId, Guid MembershipId, Guid EmployeeId, string WorkplaceStamp)
{
    internal bool Valid => TenantId != Guid.Empty && CompanyId != Guid.Empty && BranchId != Guid.Empty &&
        AccountId != Guid.Empty && MembershipId != Guid.Empty && EmployeeId != Guid.Empty &&
        PeriodResponsibilityTransfer.Digest(WorkplaceStamp);

    internal bool DifferentPerson(TransferWorkplace other) => AccountId != other.AccountId &&
        MembershipId != other.MembershipId && EmployeeId != other.EmployeeId;
}

// These are exactly the immutable recipient delivery fields and seals which
// already exist. The adapter verifies approval and payload seal; it must NOT
// read period_source or rebuild a projection from today's mutable records.
internal sealed record TransferDeliveryPin(PeriodDelivery Delivery, Guid SeriesId, int ContractVersion,
    string PayloadKey, Guid ApprovalRequestId)
{
    // Build from the actual existing receipt/projection/approval contracts.
    // The existing sealer verifies exact target, branch, revision and canonical
    // payload. Discard its result: no payload accompanies the transfer pin.
    internal static TransferDeliveryPin? Bind(PeriodDelivery? delivery, PeriodProjection? projection,
        PeriodDecision? approval)
    {
        if (delivery is not { } d || projection is not { } p || string.IsNullOrEmpty(p.Payload) ||
            approval is not { Approved: true } a ||
            (a.TenantId, a.CompanyId, a.PeriodId) != (d.TenantId, d.CompanyId, d.PeriodId) ||
            a.ReviewerId == Guid.Empty || a.ActorId == Guid.Empty || a.MembershipId == Guid.Empty ||
            a.ReviewerId == d.EmployeeId || a.ActorId == d.ApplicantId || a.MembershipId == d.ApplicantMembershipId ||
            a.DecidedAt.Kind != DateTimeKind.Utc) return null;
        var pin = new TransferDeliveryPin(d, p.SeriesId, p.ContractVersion, p.PayloadKey, a.RequestId);
        if (!pin.Valid) return null;
        try
        {
            if (d.Recipient == PeriodRecipient.Payroll) _ = PeriodProjectionWriter.Payroll(d, p);
            else _ = PeriodProjectionWriter.Projects(d, p);
            return pin;
        }
        catch (ModuleException e) when (e.Failure == Failure.Conflict) { return null; }
    }

    internal bool Valid => Delivery is { } d && d.TenantId != Guid.Empty && d.CompanyId != Guid.Empty &&
        d.PeriodId != Guid.Empty && d.Recipient is PeriodRecipient.Payroll or PeriodRecipient.Projects &&
        d.BranchId != Guid.Empty && d.EmployeeId != Guid.Empty && d.ApplicantId != Guid.Empty &&
        d.ApplicantMembershipId != Guid.Empty && d.Version > 0 && SeriesId != Guid.Empty &&
        d.PreviousId != Guid.Empty && d.PreviousId != d.PeriodId &&
        (d.PreviousId is null) == (SeriesId == d.PeriodId) &&
        (d.Version != 1 || d.PreviousId is null) && ContractVersion == 1 &&
        ApprovalRequestId != Guid.Empty && PeriodResponsibilityTransfer.Month(d.Month) &&
        PeriodResponsibilityTransfer.Digest(d.SourceKey) && PeriodResponsibilityTransfer.Digest(PayloadKey);
}

// Current recipient head is a trusted, already committed receipt, distinct for
// each recipient. No head is valid only for the first approved series item.
internal readonly record struct TransferInboxHead(Guid TenantId, Guid CompanyId, PeriodRecipient Recipient,
    Guid SeriesId, string Month, Guid PeriodId, long Version, Guid ReceiptId)
{
    internal bool Precedes(TransferDeliveryPin original)
    {
        var d = original.Delivery;
        return d.PreviousId == PeriodId && PeriodId != Guid.Empty && ReceiptId != Guid.Empty &&
            TenantId == d.TenantId && CompanyId == d.CompanyId && Recipient == d.Recipient &&
            SeriesId == original.SeriesId && Month == d.Month && Version > 0 && Version < d.Version;
    }
}

internal sealed record PeriodTransferBasis(TransferDeliveryPin Original, TransferDeliveryPin Successor,
    TransferWorkplace CurrentApplicant, TransferInboxHead? Head)
{
    internal bool Valid
    {
        get
        {
            if (Original is not { Valid: true } || Successor is not { Valid: true } || !CurrentApplicant.Valid)
                return false;
            var old = Original.Delivery;
            var next = Successor.Delivery;
            return old.TenantId == next.TenantId && old.CompanyId == next.CompanyId &&
                old.Recipient == next.Recipient && old.BranchId != next.BranchId &&
                old.EmployeeId == next.EmployeeId && old.ApplicantId == next.ApplicantId &&
                old.ApplicantMembershipId == next.ApplicantMembershipId && old.Month == next.Month &&
                Original.SeriesId == Successor.SeriesId && Original.ApprovalRequestId != Successor.ApprovalRequestId &&
                next.PreviousId == old.PeriodId && next.Version > old.Version &&
                old.PreviousId != next.PeriodId && Head?.PeriodId != next.PeriodId &&
                (CurrentApplicant.TenantId, CurrentApplicant.CompanyId, CurrentApplicant.BranchId,
                 CurrentApplicant.AccountId, CurrentApplicant.MembershipId, CurrentApplicant.EmployeeId) ==
                (next.TenantId, next.CompanyId, next.BranchId, next.ApplicantId, next.ApplicantMembershipId, next.EmployeeId) &&
                (old.PreviousId is null ? Head is null : Head is { } head && head.Precedes(Original));
        }
    }
}

// Readiness is newly verified, not a permission from a past snapshot. In
// particular, no existing committed receiver receipt, pending reserved attempt
// or missing predecessor is waived by a transfer vote.
internal sealed record PeriodTransferState(PeriodTransferBasis Basis,
    bool OriginalApproved, bool SuccessorApproved, bool OriginalSealVerified, bool SuccessorSealVerified,
    bool ApplicantActive, bool OriginalUnreceived, bool SuccessorUnreceived, bool NoActiveAttempt,
    bool RecipientPolicySatisfied)
{
    internal bool Ready => Basis is { Valid: true } && OriginalApproved && SuccessorApproved &&
        OriginalSealVerified && SuccessorSealVerified && ApplicantActive && OriginalUnreceived &&
        SuccessorUnreceived && NoActiveAttempt && RecipientPolicySatisfied;
}

internal enum TransferSide { Original = 1, New }
internal enum TransferVote { Approve = 1, Reject }
internal enum PeriodTransferStatus { Denied, Invalid, Stale, AlreadyDecided, Rejected, Pending, Recorded, Authorized, Replay }

internal sealed record PeriodTransferRequest(Guid Id, PeriodTransferBasis Basis, DateTime RequestedAt)
{
    internal bool Valid => Id != Guid.Empty && Basis is { Valid: true } && RequestedAt.Kind == DateTimeKind.Utc &&
        Id != Basis.Original.Delivery.PeriodId && Id != Basis.Successor.Delivery.PeriodId &&
        Id != Basis.Original.ApprovalRequestId && Id != Basis.Successor.ApprovalRequestId && Id != Basis.Head?.ReceiptId;
}

internal readonly record struct TransferSigner(TransferWorkplace Workplace, Guid SessionId, long PermissionRevision)
{
    internal bool Valid => Workplace.Valid && SessionId != Guid.Empty && PermissionRevision > 0;
}

// Per-attempt targeted authority for one exact request and side. IsCaller
// denotes the actual authenticated caller, never an impersonated other voter.
// At final admission both original personal sessions and rights must still
// be live at the trusted adapter's authorization point.
internal sealed record PeriodTransferAccess(PeriodTransferRequest For, TransferSide Side, TransferSigner Signer,
    bool IsCaller, bool PersonalSessionActive, bool MayConfirm);

internal sealed record PeriodTransferDecision(Guid Id, PeriodTransferRequest Request, TransferSide Side,
    TransferSigner Signer, TransferVote Vote, DateTime DecidedAt);
internal sealed record PeriodTransferAuthorization(Guid Id, PeriodTransferRequest Request,
    Guid OriginalDecisionId, Guid NewDecisionId, DateTime AuthorizedAt);

// Exactly one persisted immutable ticket, its two append-only votes and any
// terminal authorization; KnownIds includes reserved request/vote/authorization
// IDs in this tenant/company. CompetingAuthorization is the authoritative
// existence check for the original delivery+recipient across OTHER tickets.
internal sealed record PeriodTransferJournal(PeriodTransferRequest Request,
    ImmutableArray<PeriodTransferDecision> Decisions, PeriodTransferAuthorization? Authorization,
    ImmutableHashSet<Guid> KnownIds, bool CompetingAuthorization);

internal sealed record PeriodTransferDecisionResult(PeriodTransferStatus Status, PeriodTransferDecision? Decision = null,
    PeriodTransferDecision? NewlyRecorded = null);
internal sealed record PeriodTransferResult(PeriodTransferStatus Status, PeriodTransferAuthorization? Authorization = null,
    PeriodTransferAuthorization? NewlyAuthorized = null);

internal static class PeriodResponsibilityTransfer
{
    internal static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitUpper);
    internal static bool Month(string? value) => value is { Length: 7 } &&
        DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out _);

    private static bool SignerFits(PeriodTransferRequest request, TransferSide side, TransferSigner signer)
    {
        if (!request.Valid || !signer.Valid || !Enum.IsDefined(side)) return false;
        var basis = request.Basis;
        var target = side == TransferSide.Original ? basis.Original.Delivery : basis.Successor.Delivery;
        var workplace = signer.Workplace;
        return (workplace.TenantId, workplace.CompanyId, workplace.BranchId) ==
            (target.TenantId, target.CompanyId, target.BranchId) &&
            workplace.DifferentPerson(basis.CurrentApplicant);
    }

    private static bool Entitled(PeriodTransferRequest request, TransferSide side, PeriodTransferAccess? access) =>
        access is { PersonalSessionActive: true, MayConfirm: true } && request == access.For &&
        access.Side == side && SignerFits(request, side, access.Signer);

    private static bool SameBasis(PeriodTransferRequest request, PeriodTransferState? current) =>
        current is { Ready: true } && current.Basis == request.Basis;

    private static bool Reserved(PeriodTransferRequest request, Guid id) =>
        id == Guid.Empty || id == request.Id || id == request.Basis.Original.Delivery.PeriodId ||
        id == request.Basis.Successor.Delivery.PeriodId || id == request.Basis.Original.ApprovalRequestId ||
        id == request.Basis.Successor.ApprovalRequestId || id == request.Basis.Head?.ReceiptId;

    private static bool ValidJournal(PeriodTransferRequest request, PeriodTransferJournal? journal)
    {
        if (!request.Valid || journal is null || journal.Request != request || journal.Decisions.IsDefault ||
            journal.Decisions.Length > 2 || journal.KnownIds is null || !journal.KnownIds.Contains(request.Id) ||
            journal.Decisions.Any(d => d is null || d.Request != request || !Enum.IsDefined(d.Vote) ||
                !SignerFits(request, d.Side, d.Signer) || Reserved(request, d.Id) || !journal.KnownIds.Contains(d.Id) ||
                d.DecidedAt.Kind != DateTimeKind.Utc || d.DecidedAt < request.RequestedAt) ||
            journal.Decisions.DistinctBy(d => d.Id).Count() != journal.Decisions.Length ||
            journal.Decisions.DistinctBy(d => d.Side).Count() != journal.Decisions.Length)
            return false;

        if (journal.Decisions is [var first, var second] &&
            (!first.Signer.Workplace.DifferentPerson(second.Signer.Workplace) || first.Signer.SessionId == second.Signer.SessionId))
            return false;
        if (journal.Authorization is not { } authorization) return true;
        var old = journal.Decisions.SingleOrDefault(d => d.Side == TransferSide.Original);
        var next = journal.Decisions.SingleOrDefault(d => d.Side == TransferSide.New);
        return old is { Vote: TransferVote.Approve } && next is { Vote: TransferVote.Approve } &&
            authorization.Request == request && !Reserved(request, authorization.Id) &&
            authorization.Id != old.Id && authorization.Id != next.Id && journal.KnownIds.Contains(authorization.Id) &&
            authorization.OriginalDecisionId == old.Id && authorization.NewDecisionId == next.Id &&
            authorization.AuthorizedAt.Kind == DateTimeKind.Utc &&
            authorization.AuthorizedAt >= old.DecidedAt && authorization.AuthorizedAt >= next.DecidedAt;
    }

    // A trusted server-clock rollback cannot turn a future-dated vote or
    // authorization into a currently valid decision/replay. Exact replay at
    // or after the recorded instant remains valid.
    private static bool JournalAt(PeriodTransferJournal journal, DateTime serverNow) =>
        journal.Decisions.All(d => d.DecidedAt <= serverNow) &&
        (journal.Authorization is null || journal.Authorization.AuthorizedAt <= serverNow);

    // Reuse the same immutable-journal checks for controlled restart. No
    // confirmation right is conferred by validating historical evidence.
    internal static bool ValidHistoricalJournal(PeriodTransferRequest request, PeriodTransferJournal? journal,
        DateTime serverNow) => serverNow.Kind == DateTimeKind.Utc && serverNow >= request.RequestedAt &&
        ValidJournal(request, journal) && JournalAt(journal!, serverNow);

    // The adapter stores a new vote once under a unique request+side lock.
    // This computation never overwrites a decision, approves implicitly or
    // returns evidence to an unauthorized actor.
    internal static PeriodTransferDecisionResult Decide(PeriodTransferRequest request, PeriodTransferState? current,
        PeriodTransferJournal? journal, TransferSide side, Guid decisionId, TransferVote vote,
        PeriodTransferAccess? access, DateTime serverNow)
    {
        if (!Entitled(request, side, access) || access is not { IsCaller: true })
            return new(PeriodTransferStatus.Denied);
        if (!ValidJournal(request, journal) || Reserved(request, decisionId) || !Enum.IsDefined(vote) ||
            serverNow.Kind != DateTimeKind.Utc || serverNow < request.RequestedAt)
            return new(PeriodTransferStatus.Invalid);
        if (!SameBasis(request, current)) return new(PeriodTransferStatus.Stale);
        var trusted = journal!;
        if (!JournalAt(trusted, serverNow)) return new(PeriodTransferStatus.Invalid);
        if (trusted.CompetingAuthorization) return new(PeriodTransferStatus.AlreadyDecided);

        var prior = trusted.Decisions.SingleOrDefault(d => d.Id == decisionId);
        if (prior is not null)
        {
            if (prior.Side != side || prior.Signer != access.Signer || prior.Vote != vote)
                return new(PeriodTransferStatus.AlreadyDecided);
            return new(PeriodTransferStatus.Replay, prior);
        }
        if (trusted.KnownIds.Contains(decisionId) || trusted.Authorization is not null ||
            trusted.Decisions.Any(d => d.Side == side))
            return new(PeriodTransferStatus.AlreadyDecided);
        if (trusted.Decisions.Any(d => d.Vote == TransferVote.Reject))
            return new(PeriodTransferStatus.Rejected);
        if (trusted.Decisions.Any(d => !d.Signer.Workplace.DifferentPerson(access.Signer.Workplace) ||
            d.Signer.SessionId == access.Signer.SessionId))
            return new(PeriodTransferStatus.Denied);

        var decision = new PeriodTransferDecision(decisionId, request, side, access.Signer, vote, serverNow);
        return new(PeriodTransferStatus.Recorded, decision, decision);
    }

    // Final admission prepares a single exact original-delivery responsibility
    // authorization, not a receive, ACK, successor authorization or generic
    // branch/role grant. Persist/consume only once under the future adapter's
    // unique original-recipient key and current domain/identity locks.
    internal static PeriodTransferResult Authorize(PeriodTransferRequest request, PeriodTransferState? current,
        PeriodTransferJournal? journal, Guid authorizationId, PeriodTransferAccess? oldAccess,
        PeriodTransferAccess? newAccess, DateTime serverNow)
    {
        if (!Entitled(request, TransferSide.Original, oldAccess) ||
            !Entitled(request, TransferSide.New, newAccess) ||
            oldAccess!.IsCaller == newAccess!.IsCaller ||
            !oldAccess.Signer.Workplace.DifferentPerson(newAccess.Signer.Workplace) ||
            oldAccess.Signer.SessionId == newAccess.Signer.SessionId)
            return new(PeriodTransferStatus.Denied);
        if (!ValidJournal(request, journal) || Reserved(request, authorizationId) ||
            serverNow.Kind != DateTimeKind.Utc || serverNow < request.RequestedAt)
            return new(PeriodTransferStatus.Invalid);
        if (!SameBasis(request, current)) return new(PeriodTransferStatus.Stale);
        var trusted = journal!;
        if (!JournalAt(trusted, serverNow)) return new(PeriodTransferStatus.Invalid);
        if (trusted.CompetingAuthorization) return new(PeriodTransferStatus.AlreadyDecided);
        if (trusted.Decisions.Any(d => d.Vote == TransferVote.Reject))
            return new(PeriodTransferStatus.Rejected);
        var old = trusted.Decisions.SingleOrDefault(d => d.Side == TransferSide.Original);
        var next = trusted.Decisions.SingleOrDefault(d => d.Side == TransferSide.New);
        if (old is null || next is null) return new(PeriodTransferStatus.Pending);
        if (old.Signer != oldAccess.Signer || next.Signer != newAccess.Signer)
            return new(PeriodTransferStatus.Denied);
        if (serverNow < old.DecidedAt || serverNow < next.DecidedAt)
            return new(PeriodTransferStatus.Invalid);

        if (trusted.Authorization is { } prior)
            return prior.Id == authorizationId ? new(PeriodTransferStatus.Replay, prior) : new(PeriodTransferStatus.AlreadyDecided);
        if (trusted.KnownIds.Contains(authorizationId)) return new(PeriodTransferStatus.AlreadyDecided);
        var authorization = new PeriodTransferAuthorization(authorizationId, request, old.Id, next.Id, serverNow);
        return new(PeriodTransferStatus.Authorized, authorization, authorization);
    }
}
