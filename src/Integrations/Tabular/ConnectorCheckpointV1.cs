using System.Collections.Immutable;

namespace CraftOS.Integrations;

// Pure synthetic checkpoint policy. No registration, authorization, transport,
// storage, clock, retry scheduler, or durable/atomic receipt is provided here.
public static class ConnectorCheckpointV1
{
    public const string Contract = "craftos.connector-checkpoint/1";
    public const int MaximumItems = 200;
    public const int MaximumAttempts = 3;
    // Per synthetic registration, per identity type. Never evict or reset
    // history to make room. Capacity exhaustion requires a separate design.
    public const int MaximumBatchIds = 64;
    public const int MaximumAttemptIds = MaximumBatchIds * MaximumAttempts;
    public const int MaximumReceiptIds = MaximumAttemptIds;

    public enum Stage { Idle, Ready, InFlight, RetryWaiting, Blocked }
    public enum Disposition
    {
        Denied, Conflict, Blocked, Offline, NotDue, Begun, AttemptStarted,
        RetryScheduled, Accepted, Uncertain, Exhausted, Repeat
    }
    public enum Permit { Unknown, Allowed, Revoked }
    public enum ReceiptKind { WholeBatchAccepted = 1, DefinitelyNotAccepted = 2, Unknown = 3 }

    // SourceId is an explicit local definition, not an external account or host.
    // Generation is pinned to one registration fixture; never auto-rebind.
    public sealed record Scope(Guid TenantId, Guid CompanyId, Guid SourceId, Guid ConnectorInstanceId, long Generation)
    {
        public override string ToString() => nameof(Scope);
    }

    public sealed record Observation(Scope? Scope, Permit Permit, bool Online,
        DateTimeOffset NowUtc, DateTimeOffset ExpiresUtc)
    {
        public override string ToString() => nameof(Observation);
    }

    // A local, contiguous technical position, NOT provider ordering or an inferred vendor cursor.
    public sealed record Checkpoint(long Position, Guid? LastBatchId)
    {
        public override string ToString() => nameof(Checkpoint);
    }

    // Fingerprint is an explicitly supplied synthetic marker, not a computed hash,
    // a cryptographic proof, an external/business identity or a permission.
    public sealed record Item(Scope? Scope, long Position, Guid LocalId, string? Fingerprint)
    {
        public override string ToString() => nameof(Item);
    }

    public sealed record Batch(string? Version, Scope? Scope, Guid Id, Checkpoint? Previous,
        long EndPosition, ImmutableArray<Item?> Items)
    {
        public override string ToString() => nameof(Batch);

        public bool Same(Batch? other) => other is not null &&
            StringComparer.Ordinal.Equals(Version, other.Version) && Scope == other.Scope &&
            Id == other.Id && Previous == other.Previous && EndPosition == other.EndPosition &&
            !Items.IsDefault && !other.Items.IsDefault && Items.SequenceEqual(other.Items);
    }

    public sealed record Attempt(Guid Id, int Number, DateTimeOffset IssuedUtc)
    {
        public override string ToString() => nameof(Attempt);
    }

    public sealed record Receipt(Batch? Batch, Attempt? Attempt, Guid Id, ReceiptKind Kind, int AcceptedCount,
        DateTimeOffset RecordedUtc)
    {
        public override string ToString() => nameof(Receipt);

        public bool Same(Receipt? other) => other is not null && Batch is not null &&
            Batch.Same(other.Batch) && Attempt == other.Attempt && Id == other.Id &&
            Kind == other.Kind && AcceptedCount == other.AcceptedCount && RecordedUtc == other.RecordedUtc;
    }

    public sealed record Result(Disposition Disposition, Progress? Next = null)
    {
        public override string ToString() => nameof(Result);
    }

    public sealed class Progress
    {
        private sealed record Snapshot(Checkpoint Checkpoint, Batch? Pending, Stage Stage,
            ImmutableArray<Attempt> Attempts, ImmutableArray<Receipt> Receipts, Receipt? LastCompleted,
            DateTimeOffset LastUtc, DateTimeOffset? RetryAtUtc,
            ImmutableHashSet<Guid> BatchIds, ImmutableHashSet<Guid> AttemptIds,
            ImmutableHashSet<Guid> ReceiptIds);

        private readonly Snapshot _snapshot;
        private Progress(Scope scope, Snapshot snapshot) => (Scope, _snapshot) = (scope, snapshot);

        public Scope Scope { get; }
        public Checkpoint Checkpoint => _snapshot.Checkpoint;
        public Stage Stage => _snapshot.Stage;
        public int AttemptCount => _snapshot.Attempts.Length;
        public DateTimeOffset? RetryAtUtc => _snapshot.RetryAtUtc;
        public override string ToString() => nameof(Progress);

        // Start only an explicitly empty synthetic stream. Existing registration
        // or actual recovered progress is deliberately not constructed by this helper.
        public static Progress? Create(Scope? scope, Observation? current) =>
            ValidScope(scope) && current is { Online: true } && Current(scope!, current, null)
                ? new(scope!, new(new(0, null), null, ConnectorCheckpointV1.Stage.Idle, [], [], null, current.NowUtc, null,
                    ImmutableHashSet<Guid>.Empty, ImmutableHashSet<Guid>.Empty, ImmutableHashSet<Guid>.Empty))
                : null;

        private Result Add(Disposition disposition, Snapshot next) => new(disposition, new(Scope, next));

        private bool Observe(Observation? current) => Current(Scope, current, _snapshot.LastUtc);

        public Result Begin(Batch? batch, Observation? current)
        {
            if (current is null || !Observe(current) || !ValidBatch(batch, Scope))
                return new(Disposition.Denied);
            if (!current.Online) return new(Disposition.Offline);
            var proposed = batch!;
            if (_snapshot.LastCompleted is { Batch: { } prior } && prior.Id == proposed.Id)
                return new(prior.Same(proposed) ? Disposition.Repeat : Disposition.Conflict);
            if (_snapshot.Pending is { } pending)
            {
                if (pending.Id == proposed.Id)
                    return new(pending.Same(proposed) ? Disposition.Repeat : Disposition.Conflict);
                return new(_snapshot.BatchIds.Contains(proposed.Id) ? Disposition.Conflict : Disposition.Blocked);
            }
            if (_snapshot.BatchIds.Contains(proposed.Id) || proposed.Previous != Checkpoint)
                return new(Disposition.Conflict);
            if (_snapshot.BatchIds.Count >= MaximumBatchIds)
                return new(Disposition.Blocked);
            return Add(Disposition.Begun, _snapshot with
            {
                Pending = proposed, Stage = ConnectorCheckpointV1.Stage.Ready, Attempts = [], Receipts = [],
                LastUtc = current.NowUtc, RetryAtUtc = null,
                BatchIds = _snapshot.BatchIds.Add(proposed.Id)
            });
        }

        public Result Start(Guid attemptId, Observation? current)
        {
            if (current is null || !Observe(current) || attemptId == Guid.Empty || _snapshot.Pending is null)
                return new(Disposition.Denied);
            if (!current.Online) return new(Disposition.Offline);
            if (Stage is not (ConnectorCheckpointV1.Stage.Ready or ConnectorCheckpointV1.Stage.RetryWaiting)) return new(Disposition.Blocked);
            if (_snapshot.RetryAtUtc is { } retry && current.NowUtc < retry) return new(Disposition.NotDue);
            if (_snapshot.AttemptIds.Contains(attemptId)) return new(Disposition.Conflict);
            if (_snapshot.Attempts.Length >= MaximumAttempts || _snapshot.AttemptIds.Count >= MaximumAttemptIds ||
                _snapshot.ReceiptIds.Count >= MaximumReceiptIds)
                return new(Disposition.Blocked);
            var attempt = new Attempt(attemptId, _snapshot.Attempts.Length + 1, current.NowUtc);
            return Add(Disposition.AttemptStarted, _snapshot with
            {
                Stage = ConnectorCheckpointV1.Stage.InFlight, Attempts = _snapshot.Attempts.Add(attempt),
                LastUtc = current.NowUtc, RetryAtUtc = null,
                AttemptIds = _snapshot.AttemptIds.Add(attemptId)
            });
        }

        public Result Acknowledge(Receipt? receipt, Observation? current)
        {
            // Validate current observation, complete immutable batch and attempt
            // binding BEFORE consulting any prior receipt or returning any result.
            if (current is null || !Observe(current) || !ValidReceipt(receipt, Scope, current.NowUtc))
                return new(Disposition.Denied);
            if (!current.Online) return new(Disposition.Offline);

            var supplied = receipt!;
            if (_snapshot.LastCompleted is { Batch: { } completed, Attempt: { } completedAttempt } last &&
                completed.Same(supplied.Batch) && completedAttempt == supplied.Attempt)
                return new(last.Same(supplied) ? Disposition.Repeat : Disposition.Conflict);

            if (_snapshot.Pending is not { } pending || !pending.Same(supplied.Batch) ||
                !_snapshot.Attempts.Contains(supplied.Attempt!))
                return new(Disposition.Denied);

            // Within the bounded pending history, ID reuse and conflicting
            // results for one attempt cannot advance a position.
            foreach (var prior in _snapshot.Receipts)
            {
                if (prior.Id == supplied.Id || prior.Attempt == supplied.Attempt)
                    return new(prior.Same(supplied) ? Disposition.Repeat : Disposition.Conflict);
            }
            if (_snapshot.ReceiptIds.Contains(supplied.Id)) return new(Disposition.Conflict);
            if (Stage != ConnectorCheckpointV1.Stage.InFlight || _snapshot.Attempts[^1] != supplied.Attempt)
                return new(Disposition.Denied);
            if (_snapshot.ReceiptIds.Count >= MaximumReceiptIds) return new(Disposition.Blocked);

            var recorded = _snapshot.Receipts.Add(supplied);
            var identityLedger = _snapshot.ReceiptIds.Add(supplied.Id);
            if (supplied.Kind == ReceiptKind.WholeBatchAccepted)
                return Add(Disposition.Accepted, _snapshot with
                {
                    Checkpoint = new(pending.EndPosition, pending.Id), Pending = null,
                    Stage = ConnectorCheckpointV1.Stage.Idle, Attempts = [], Receipts = [], LastCompleted = supplied,
                    LastUtc = current.NowUtc, RetryAtUtc = null, ReceiptIds = identityLedger
                });

            // Unknown outcome is terminal for this fixture: no blind retry.
            if (supplied.Kind == ReceiptKind.Unknown)
                return Add(Disposition.Uncertain, _snapshot with
                {
                    Stage = ConnectorCheckpointV1.Stage.Blocked, Receipts = recorded, LastUtc = current.NowUtc,
                    ReceiptIds = identityLedger
                });

            if (AttemptCount == MaximumAttempts)
                return Add(Disposition.Exhausted, _snapshot with
                {
                    Stage = ConnectorCheckpointV1.Stage.Blocked, Receipts = recorded, LastUtc = current.NowUtc,
                    ReceiptIds = identityLedger
                });

            return Add(Disposition.RetryScheduled, _snapshot with
            {
                Stage = ConnectorCheckpointV1.Stage.RetryWaiting, Receipts = recorded, LastUtc = current.NowUtc,
                RetryAtUtc = current.NowUtc.AddSeconds(AttemptCount * 30), ReceiptIds = identityLedger
            });
        }
    }

    private static bool ValidScope(Scope? scope) => scope is not null &&
        scope.TenantId != Guid.Empty && scope.CompanyId != Guid.Empty && scope.SourceId != Guid.Empty &&
        scope.ConnectorInstanceId != Guid.Empty && scope.Generation > 0;

    // Exact UTC; reserve 60 seconds for the bounded synthetic retry arithmetic.
    private static bool ValidUtc(DateTimeOffset utc) => utc.Offset == TimeSpan.Zero &&
        utc > DateTimeOffset.MinValue && utc <= DateTimeOffset.MaxValue.AddSeconds(-60);

    private static bool Current(Scope scope, Observation? observed, DateTimeOffset? previous) =>
        observed is { Permit: Permit.Allowed } && observed.Scope == scope &&
        ValidUtc(observed.NowUtc) && observed.ExpiresUtc.Offset == TimeSpan.Zero &&
        observed.NowUtc < observed.ExpiresUtc && (previous is null || observed.NowUtc >= previous.Value);

    private static bool ValidCheckpoint(Checkpoint? point) => point is not null && point.Position >= 0 &&
        (point.Position == 0 ? point.LastBatchId is null : point.LastBatchId is Guid id && id != Guid.Empty);

    private static bool ValidBatch(Batch? batch, Scope scope)
    {
        var previous = batch?.Previous;
        if (batch is null || previous is null || !StringComparer.Ordinal.Equals(batch.Version, Contract) || batch.Scope != scope ||
            batch.Id == Guid.Empty || !ValidCheckpoint(previous) || previous.LastBatchId == batch.Id ||
            batch.Items.IsDefault || batch.Items.Length is < 1 or > MaximumItems ||
            previous.Position > long.MaxValue - batch.Items.Length ||
            batch.EndPosition != previous.Position + batch.Items.Length)
            return false;
        var ids = new HashSet<Guid>();
        var next = previous.Position;
        foreach (var item in batch.Items)
        {
            var fingerprint = item?.Fingerprint;
            if (item is null || item.Scope != scope || item.Position != ++next || item.LocalId == Guid.Empty ||
                !ids.Add(item.LocalId) || fingerprint is not { Length: 64 } ||
                !fingerprint.All(char.IsAsciiHexDigitLower))
                return false;
        }
        return next == batch.EndPosition;
    }

    private static bool ValidReceipt(Receipt? receipt, Scope scope, DateTimeOffset now) =>
        receipt is not null && ValidBatch(receipt.Batch, scope) && receipt.Id != Guid.Empty &&
        receipt.Attempt is { Number: >= 1 and <= MaximumAttempts } attempt && attempt.Id != Guid.Empty &&
        ValidUtc(attempt.IssuedUtc) && ValidUtc(receipt.RecordedUtc) &&
        attempt.IssuedUtc <= receipt.RecordedUtc && receipt.RecordedUtc <= now &&
        (receipt.Kind switch
        {
            ReceiptKind.WholeBatchAccepted => receipt.AcceptedCount == receipt.Batch!.Items.Length,
            ReceiptKind.DefinitelyNotAccepted or ReceiptKind.Unknown => receipt.AcceptedCount == 0,
            _ => false
        });

    // Durable receipt uniqueness, atomic checkpoint/effect, crash recovery,
    // reconciliation and real connector registration/revocation are separate.
    // No provider/credentials/files/network/service install, even in this fixture.
}
