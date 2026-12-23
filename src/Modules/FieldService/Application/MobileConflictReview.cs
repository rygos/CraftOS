using System.Collections.Immutable;

namespace CraftOS.FieldService;

// Pure admission model for the own, explicitly assigned order only. All access,
// receipt, current state and ledger values are TRUSTED server-side inputs.
// Never construct these from a mobile request/claim without authoritative reads.
// Exact local SQLCipher profile identity (tenant/company/account/device).
// Branch, membership, person and workplace revision are access pins, never
// a new identity namespace in which a terminal ID may be reused.
internal readonly record struct ConflictProfileScope(Guid TenantId, Guid CompanyId, Guid UserId, Guid DeviceId);

internal readonly record struct ConflictWorkScope(WorkContext Work, Guid EmployeeId, Guid DeviceId,
    Guid AppointmentId, Guid AssignmentId, long AssignmentRevision, long AllocationRevision, string WorkplaceStamp)
{
    internal ConflictProfileScope Profile => new(Work.TenantId, Work.CompanyId, Work.UserId, DeviceId);

    internal bool Valid => Work.Valid && EmployeeId != Guid.Empty && DeviceId != Guid.Empty &&
        AppointmentId != Guid.Empty && AssignmentId != Guid.Empty && AssignmentRevision > 0 && AllocationRevision > 0 &&
        WorkplaceStamp is { Length: 64 } && WorkplaceStamp.All(char.IsAsciiHexDigitUpper);
}

internal enum CriticalOperationKind { Material = 1, Money }
internal enum ConflictReceiptState { Conflict = 1, Acknowledged, Pending }
internal enum ManualConflictChoice { Abandon = 1, RetryAsNew, ReplaceAsNew }
internal enum ConflictDecisionStatus { Denied, Invalid, Stale, AlreadyDecided, Accepted, Replay }

// Digests pin typed canonical content from the domain owner, not untrusted
// client-declared hashes. This layer neither interprets nor stores raw payloads.
internal readonly record struct ConflictOperation(ConflictWorkScope Scope, CriticalOperationKind Kind,
    Guid TargetId, Guid OperationId, long ExpectedRevision, string PayloadDigest)
{
    internal bool Valid => Scope.Valid && Enum.IsDefined(Kind) && TargetId != Guid.Empty && OperationId != Guid.Empty &&
        ExpectedRevision >= 0 && MobileConflictReview.ValidDigest(PayloadDigest);
}

internal readonly record struct ConflictServerState(ConflictWorkScope Scope, CriticalOperationKind Kind,
    Guid TargetId, long Revision, string PayloadDigest)
{
    internal bool For(ConflictOperation operation) => Scope == operation.Scope && Kind == operation.Kind &&
        TargetId == operation.TargetId && Revision >= 0 && MobileConflictReview.ValidDigest(PayloadDigest);
}

internal readonly record struct TerminalConflictReceipt(Guid ReceiptId, ConflictOperation Operation,
    ConflictReceiptState State, ConflictServerState ConflictServer)
{
    internal bool Valid => ReceiptId != Guid.Empty && ReceiptId != Operation.OperationId &&
        State == ConflictReceiptState.Conflict && Operation.Valid && ConflictServer.For(Operation);
}

// Exact per-attempt authority for this terminal receipt, operation, kind and
// resource (including the original immutable hashes). A grant for another
// material or money target in the same assignment is never interchangeable.
internal sealed record ManualConflictAccess(ConflictWorkScope Scope, TerminalConflictReceipt For,
    bool PersonalSessionActive, bool DeviceAuthorized,
    bool Assigned, bool MayCompare, bool MayDecide, bool MayPrepareNew);
internal readonly record struct ManualConflictBasis(TerminalConflictReceipt Original, ConflictServerState Server);
internal readonly record struct ManualConflictRequest(Guid DecisionId, ManualConflictBasis Basis, ManualConflictChoice Choice,
    Guid? NewOperationId = null, string? NewPayloadDigest = null);
internal sealed record ManualConflictDecision(ManualConflictRequest Request, ConflictOperation? PreparedOperation);

// A persisted ledger must reserve both decision and new operation IDs under
// the same transaction. This pure snapshot does not confer concurrency safety.
internal sealed record ManualConflictLedger(ConflictProfileScope Profile, ImmutableArray<ManualConflictDecision> Decisions,
    ImmutableHashSet<Guid> KnownOperationIds, ImmutableHashSet<Guid> KnownReceiptIds);

internal sealed record ManualConflictResult(ConflictDecisionStatus Status,
    ManualConflictDecision? Decision = null, ConflictOperation? NewlyPrepared = null);

internal static class MobileConflictReview
{
    internal static bool ValidDigest(string? digest) => digest is { Length: 64 } && digest.All(char.IsAsciiHexDigitLower);

    private static bool MayCompare(ManualConflictAccess? current, TerminalConflictReceipt original) =>
        current is { PersonalSessionActive: true, DeviceAuthorized: true, Assigned: true, MayCompare: true } && original.Operation.Scope.Valid && current.Scope == original.Operation.Scope && current.For == original;

    private static bool CurrentState(TerminalConflictReceipt original, ConflictServerState server) =>
        server.For(original.Operation) && server.Revision >= original.ConflictServer.Revision &&
        (server.Revision != original.ConflictServer.Revision || server.PayloadDigest == original.ConflictServer.PayloadDigest);

    // The returned basis is for comparison only: historical original vs exact
    // current server state. No decision or write is inferred from reading it.
    internal static ManualConflictBasis? Compare(TerminalConflictReceipt original, ConflictServerState server,
        ManualConflictAccess? current) =>
        MayCompare(current, original) && original.Valid && CurrentState(original, server) ? new(original, server) : null;

    internal static ManualConflictResult Decide(TerminalConflictReceipt original, ConflictServerState server,
        ManualConflictAccess? current, ManualConflictLedger? ledger, ManualConflictRequest request)
    {
        if (!MayCompare(current, original) || current is not { MayDecide: true } ||
            (request.Choice is ManualConflictChoice.RetryAsNew or ManualConflictChoice.ReplaceAsNew && !current.MayPrepareNew))
            return new(ConflictDecisionStatus.Denied);
        if (!original.Valid || !CurrentState(original, server) || request.Basis.Original != original ||
            !CurrentState(original, request.Basis.Server) || ledger is null || ledger.Profile != original.Operation.Scope.Profile || ledger.Decisions.IsDefault ||
            ledger.KnownOperationIds is null || !ledger.KnownOperationIds.Contains(original.Operation.OperationId) ||
            ledger.KnownReceiptIds is null || !ledger.KnownReceiptIds.Contains(original.ReceiptId) ||
            ledger.KnownReceiptIds.Contains(request.DecisionId) ||
            request.DecisionId == Guid.Empty || ledger.KnownOperationIds.Contains(request.DecisionId) ||
            request.DecisionId == original.ReceiptId || request.DecisionId == original.Operation.OperationId ||
            !Enum.IsDefined(request.Choice))
            return new(ConflictDecisionStatus.Invalid);

        ConflictOperation? prepared = null;
        switch (request.Choice)
        {
            case ManualConflictChoice.Abandon:
                if (request.NewOperationId is not null || request.NewPayloadDigest is not null)
                    return new(ConflictDecisionStatus.Invalid);
                break;
            case ManualConflictChoice.RetryAsNew:
            case ManualConflictChoice.ReplaceAsNew:
                if (request.NewOperationId is not Guid next || next == Guid.Empty || next == request.DecisionId ||
                    next == original.ReceiptId || next == original.Operation.OperationId ||
                    !ValidDigest(request.NewPayloadDigest) ||
                    (request.Choice == ManualConflictChoice.RetryAsNew
                        ? request.NewPayloadDigest != original.Operation.PayloadDigest
                        : request.NewPayloadDigest == original.Operation.PayloadDigest))
                    return new(ConflictDecisionStatus.Invalid);
                prepared = original.Operation with { OperationId = next, ExpectedRevision = request.Basis.Server.Revision,
                    PayloadDigest = request.NewPayloadDigest! };
                break;
        }

        // The queue IDs are scoped to one device profile; do not read/reveal
        // foreign profile rows. The ledger view spans all orders/revisions of
        // that profile, not just the current order.
        if (ledger.Decisions.Any(d => d.Request.Basis.Original.Operation.Scope.Profile != ledger.Profile))
            return new(ConflictDecisionStatus.Denied);
        if (ledger.Decisions.Any(d => d.Request.Basis.Original.ReceiptId == request.DecisionId))
            return new(ConflictDecisionStatus.Invalid);
        // Check the decision ID across the entire trusted ledger, separately
        // from the single allowed decision for the original operation/receipt.
        var byDecision = ledger.Decisions.Where(d => d.Request.DecisionId == request.DecisionId).Take(2).ToArray();
        var byOriginal = ledger.Decisions.Where(d => d.Request.Basis.Original.Operation.OperationId == original.Operation.OperationId ||
            d.Request.Basis.Original.ReceiptId == original.ReceiptId).Take(2).ToArray();
        if (byDecision.Length > 1 || byOriginal.Length > 1)
            return new(ConflictDecisionStatus.Invalid);
        if (byDecision.Length == 1)
        {
            var prior = byDecision[0];
            if (byOriginal.Length != 1 || byOriginal[0] != prior || prior.Request != request || prior.PreparedOperation != prepared ||
                (prepared is ConflictOperation former && (!ledger.KnownOperationIds.Contains(former.OperationId) ||
                    ledger.KnownReceiptIds.Contains(former.OperationId) ||
                    ledger.Decisions.Any(d => d.Request.Basis.Original.ReceiptId == former.OperationId))))
                return new(ConflictDecisionStatus.AlreadyDecided);
            // Historical exact retry is a receipt only. Newer current state
            // may exist; rollback or different content at the same revision
            // cannot be used to replay a reviewed basis.
            if (server.Revision < request.Basis.Server.Revision ||
                (server.Revision == request.Basis.Server.Revision && server != request.Basis.Server))
                return new(ConflictDecisionStatus.Stale);
            return new(ConflictDecisionStatus.Replay, prior);
        }
        if (byOriginal.Length != 0)
            return new(ConflictDecisionStatus.AlreadyDecided);
        if (server != request.Basis.Server)
            return new(ConflictDecisionStatus.Stale);
        if (prepared is ConflictOperation candidate &&
            (ledger.KnownOperationIds.Contains(candidate.OperationId) ||
             ledger.KnownReceiptIds.Contains(candidate.OperationId) ||
             ledger.Decisions.Any(d => d.PreparedOperation?.OperationId == candidate.OperationId ||
                 d.Request.Basis.Original.Operation.OperationId == candidate.OperationId ||
                 d.Request.Basis.Original.ReceiptId == candidate.OperationId ||
                 d.Request.DecisionId == candidate.OperationId)))
            return new(ConflictDecisionStatus.AlreadyDecided);

        var decision = new ManualConflictDecision(request, prepared);
        return new(ConflictDecisionStatus.Accepted, decision, prepared);
    }
}
