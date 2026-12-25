namespace CraftOS.Automation;

// Pure synthetic decision orchestration only. Marketing remains the future
// legal-evidence owner, Communication owns eventual delivery attempts and
// Integrations owns external transport. Nothing here issues permission,
// determines a lawful basis, enqueues a message or invokes a provider.
public static class FeedbackDispatchPolicyV1
{
    public const string Contract = "craftos.feedback-dispatch/1";
    public const string Purpose = "customer-feedback-invitation";
    public const int MaximumAttempts = 3;
    public const int MaximumValidityDays = 30;
    public const int RetryDelaySeconds = 60;

    public enum Channel { Email = 1 }
    public enum BasisKind { Consent = 1, ExistingCustomerException = 2 }
    public enum Verification { Unverified, Verified }
    public enum Relation { Distinct, Repeat, Conflict }
    public enum StateKind { Pending, MockAttemptOpen, RetryEligible, SucceededMock, BlockedUnknown, FailedMock, Exhausted }
    public enum MockResult { Succeeded = 1, NotSentRetryable = 2, Unknown = 3, PermanentFailure = 4 }
    public enum DecisionKind { Denied, Conflict, Repeat, MockAttemptPrepared, MockResultRecorded }

    // Only opaque identifiers. The event identity belongs to its exact tenant,
    // company and controller. A changed recipient/invitation for the same
    // event is a content conflict, not a second independently eligible event.
    public sealed record Scope
    {
        public Guid TenantId { get; }
        public Guid CompanyId { get; }
        public Guid ControllerId { get; }
        public Guid RecipientId { get; }
        public Guid EventId { get; }
        public Guid InvitationId { get; }

        public Scope(Guid tenantId, Guid companyId, Guid controllerId, Guid recipientId, Guid eventId, Guid invitationId)
        {
            if (tenantId == Guid.Empty || companyId == Guid.Empty || controllerId == Guid.Empty ||
                recipientId == Guid.Empty || eventId == Guid.Empty || invitationId == Guid.Empty)
                throw Invalid();
            TenantId = tenantId;
            CompanyId = companyId;
            ControllerId = controllerId;
            RecipientId = recipientId;
            EventId = eventId;
            InvitationId = invitationId;
        }

        public override string ToString() => nameof(Scope);
    }

    // Verification is an externally supplied synthetic observation, not a
    // legal determination. Existing-customer exception is never inferred
    // from a customer relationship, event, channel or enum value.
    public sealed record Evidence
    {
        public Guid ReferenceId { get; }
        public long Revision { get; }
        public BasisKind Kind { get; }
        public Verification Verified { get; }

        public Evidence(Guid referenceId, long revision, BasisKind kind, Verification verified)
        {
            if (referenceId == Guid.Empty || revision <= 0 ||
                kind is not (BasisKind.Consent or BasisKind.ExistingCustomerException) ||
                verified is not (Verification.Unverified or Verification.Verified))
                throw Invalid();
            ReferenceId = referenceId;
            Revision = revision;
            Kind = kind;
            Verified = verified;
        }

        public override string ToString() => nameof(Evidence);
    }

    public sealed record Template
    {
        public Guid ReferenceId { get; }
        public long Revision { get; }

        public Template(Guid referenceId, long revision)
        {
            if (referenceId == Guid.Empty || revision <= 0) throw Invalid();
            ReferenceId = referenceId;
            Revision = revision;
        }

        public override string ToString() => nameof(Template);
    }

    public sealed record Envelope
    {
        public string Version => Contract;
        public string Use => Purpose;
        public Scope Binding { get; }
        public Channel Via { get; }
        public Evidence Basis { get; }
        public Template TemplateVersion { get; }
        public DateTimeOffset IssuedAtUtc { get; }
        public DateTimeOffset ExpiresAtUtc { get; }

        public Envelope(string? version, string? purpose, Scope binding, Channel channel,
            Evidence basis, Template template, DateTimeOffset issuedAtUtc, DateTimeOffset expiresAtUtc)
        {
            if (!StringComparer.Ordinal.Equals(version, Contract) || !StringComparer.Ordinal.Equals(purpose, Purpose) ||
                channel != Channel.Email || !ValidTime(issuedAtUtc) || !ValidTime(expiresAtUtc) ||
                expiresAtUtc <= issuedAtUtc || expiresAtUtc - issuedAtUtc > TimeSpan.FromDays(MaximumValidityDays))
                throw Invalid();
            ArgumentNullException.ThrowIfNull(binding);
            ArgumentNullException.ThrowIfNull(basis);
            ArgumentNullException.ThrowIfNull(template);
            Binding = binding;
            Via = channel;
            Basis = basis;
            TemplateVersion = template;
            IssuedAtUtc = issuedAtUtc;
            ExpiresAtUtc = expiresAtUtc;
        }

        public override string ToString() => nameof(Envelope);
    }

    public static Relation Classify(Envelope existing, Envelope incoming)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(incoming);
        var a = existing.Binding;
        var b = incoming.Binding;
        if (a.TenantId != b.TenantId || a.CompanyId != b.CompanyId ||
            a.ControllerId != b.ControllerId || a.EventId != b.EventId)
            return Relation.Distinct;
        return existing == incoming ? Relation.Repeat : Relation.Conflict;
    }

    // Every observation must be independently acquired for the exact current
    // request. None of these constructible values grants access. No clock,
    // legal service, account, provider, address, body or template resolution.
    public sealed record Observation(Scope? Binding, string? Version, string? Use, Channel Via,
        Evidence? Basis, Template? TemplateVersion, long CurrentRevision, DateTimeOffset NowUtc,
        bool SyntheticPermit, bool Withdrawn, bool Suppressed)
    {
        public override string ToString() => nameof(Observation);
    }

    public sealed record MockReceipt
    {
        public Envelope Request { get; }
        public Guid ReceiptId { get; }
        public Guid AttemptId { get; }
        public int AttemptNumber { get; }
        public MockResult Result { get; }

        public MockReceipt(Envelope request, Guid receiptId, Guid attemptId, int attemptNumber, MockResult result)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (receiptId == Guid.Empty || attemptId == Guid.Empty || attemptNumber is < 1 or > MaximumAttempts ||
                result is not (MockResult.Succeeded or MockResult.NotSentRetryable or MockResult.Unknown or MockResult.PermanentFailure))
                throw Invalid();
            Request = request;
            ReceiptId = receiptId;
            AttemptId = attemptId;
            AttemptNumber = attemptNumber;
            Result = result;
        }

        public override string ToString() => nameof(MockReceipt);
    }

    public sealed record RecordedMock(MockReceipt Receipt, DateTimeOffset RecordedAtUtc)
    {
        public override string ToString() => nameof(RecordedMock);
    }

    public sealed class Progress
    {
        public Envelope Request { get; }
        public long Revision { get; }
        public StateKind State { get; }
        public DateTimeOffset ChangedAtUtc { get; }
        public Guid? OpenAttemptId { get; }
        public int Attempts { get; }
        public IReadOnlyList<RecordedMock> Receipts { get; }

        private Progress(Envelope request, long revision, StateKind state, DateTimeOffset changed,
            Guid? open, int attempts, IEnumerable<RecordedMock> receipts)
        {
            Request = request;
            Revision = revision;
            State = state;
            ChangedAtUtc = changed;
            OpenAttemptId = open;
            Attempts = attempts;
            Receipts = Array.AsReadOnly(receipts.ToArray());
        }

        public static Progress Pending(Envelope request)
        {
            ArgumentNullException.ThrowIfNull(request);
            return new(request, 1, StateKind.Pending, request.IssuedAtUtc, null, 0, []);
        }

        internal Progress Open(Guid attemptId, DateTimeOffset now) =>
            new(Request, checked(Revision + 1), StateKind.MockAttemptOpen, now, attemptId,
                checked(Attempts + 1), Receipts);

        internal Progress Record(MockReceipt receipt, DateTimeOffset now)
        {
            var next = receipt.Result switch
            {
                MockResult.Succeeded => StateKind.SucceededMock,
                MockResult.Unknown => StateKind.BlockedUnknown,
                MockResult.PermanentFailure => StateKind.FailedMock,
                MockResult.NotSentRetryable when Attempts < MaximumAttempts => StateKind.RetryEligible,
                MockResult.NotSentRetryable => StateKind.Exhausted,
                _ => throw Invalid()
            };
            return new(Request, checked(Revision + 1), next, now, null, Attempts,
                Receipts.Append(new RecordedMock(receipt, now)));
        }

        public override string ToString() => nameof(Progress);
    }

    public sealed record Decision(DecisionKind Kind, Progress? Next)
    {
        public override string ToString() => nameof(Decision);
    }

    // Explicit invocation only. A definite mock not-sent result is the sole
    // retryable state; no schedule, queue, auto-retry or actual send exists.
    public static Decision PrepareMockAttempt(Progress? current, Observation? observed, Guid attemptId)
    {
        if (!Current(current, observed) || attemptId == Guid.Empty) return Denied();
        var progress = current!;
        if (progress.State == StateKind.MockAttemptOpen)
            return progress.OpenAttemptId == attemptId ? new(DecisionKind.Repeat, progress) : Conflict();
        if (progress.State is not (StateKind.Pending or StateKind.RetryEligible) ||
            progress.Attempts >= MaximumAttempts || progress.Receipts.Any(row => row.Receipt.AttemptId == attemptId))
            return Denied();
        var now = observed!.NowUtc;
        if (progress.State == StateKind.RetryEligible &&
            now - progress.ChangedAtUtc < TimeSpan.FromSeconds(RetryDelaySeconds)) return Denied();
        return new(DecisionKind.MockAttemptPrepared, progress.Open(attemptId, now));
    }

    // Receipt identity and immutable input must agree. A repeat is a pure
    // observation of the existing state, never another attempt or write.
    public static Decision RecordMockResult(Progress? current, Observation? observed, MockReceipt? receipt)
    {
        if (!Current(current, observed) || receipt is null) return Denied();
        var progress = current!;
        // A receipt belongs to one exact immutable envelope, not merely an
        // attempt number or caller-provided identifier. Reject foreign binding
        // before any receipt lookup or replay classification.
        if (receipt.Request != progress.Request) return Denied();
        var prior = progress.Receipts.SingleOrDefault(row => row.Receipt.ReceiptId == receipt.ReceiptId);
        if (prior is not null)
            return prior.Receipt == receipt ? new(DecisionKind.Repeat, progress) : Conflict();
        if (progress.Receipts.Any(row => row.Receipt.AttemptId == receipt.AttemptId)) return Conflict();
        if (progress.State != StateKind.MockAttemptOpen || progress.OpenAttemptId != receipt.AttemptId ||
            progress.Attempts != receipt.AttemptNumber) return Denied();
        return new(DecisionKind.MockResultRecorded, progress.Record(receipt, observed!.NowUtc));
    }

    private static bool Current(Progress? current, Observation? observed)
    {
        if (current is null || observed is null || !observed.SyntheticPermit ||
            observed.Withdrawn || observed.Suppressed || !ValidTime(observed.NowUtc)) return false;
        var request = current.Request;
        return observed.Binding == request.Binding && StringComparer.Ordinal.Equals(observed.Version, Contract) &&
            StringComparer.Ordinal.Equals(observed.Use, Purpose) && observed.Via == request.Via &&
            observed.Basis == request.Basis && request.Basis.Verified == Verification.Verified &&
            observed.TemplateVersion == request.TemplateVersion && observed.CurrentRevision == current.Revision &&
            observed.NowUtc >= current.ChangedAtUtc && observed.NowUtc < request.ExpiresAtUtc;
    }

    private static bool ValidTime(DateTimeOffset value) => value.Offset == TimeSpan.Zero &&
        value != DateTimeOffset.MinValue && value != DateTimeOffset.MaxValue;
    private static Decision Denied() => new(DecisionKind.Denied, null);
    private static Decision Conflict() => new(DecisionKind.Conflict, null);
    private static ArgumentException Invalid() => new("Invalid synthetic feedback dispatch input.");
}
