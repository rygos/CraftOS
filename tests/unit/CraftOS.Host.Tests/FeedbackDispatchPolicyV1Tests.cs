using Xunit;
using static CraftOS.Automation.FeedbackDispatchPolicyV1;

namespace CraftOS.Host.Tests;

public sealed class FeedbackDispatchPolicyV1Tests
{
    private static readonly Guid Tenant = new("10000000-0000-4000-8000-000000000001");
    private static readonly Guid Company = new("20000000-0000-4000-8000-000000000001");
    private static readonly Guid Controller = new("30000000-0000-4000-8000-000000000001");
    private static readonly Guid Recipient = new("40000000-0000-4000-8000-000000000001");
    private static readonly Guid Event = new("50000000-0000-4000-8000-000000000001");
    private static readonly Guid Invitation = new("60000000-0000-4000-8000-000000000001");
    private static readonly Guid BasisId = new("70000000-0000-4000-8000-000000000001");
    private static readonly Guid TemplateId = new("80000000-0000-4000-8000-000000000001");
    private static readonly Guid Attempt1 = new("90000000-0000-4000-8000-000000000001");
    private static readonly Guid Attempt2 = new("90000000-0000-4000-8000-000000000002");
    private static readonly Guid Attempt3 = new("90000000-0000-4000-8000-000000000003");
    private static readonly Guid Receipt1 = new("a0000000-0000-4000-8000-000000000001");
    private static readonly Guid Receipt2 = new("a0000000-0000-4000-8000-000000000002");
    private static readonly Guid Receipt3 = new("a0000000-0000-4000-8000-000000000003");
    private static readonly Guid Other = new("b0000000-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Issued = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero).AddTicks(1234567);
    private static readonly DateTimeOffset Expires = Issued.AddDays(1);

    private static Scope Binding() => new(Tenant, Company, Controller, Recipient, Event, Invitation);
    private static Evidence Basis(BasisKind kind = BasisKind.Consent, Verification verified = Verification.Verified) =>
        new(BasisId, 3, kind, verified);
    private static Template TemplateOf() => new(TemplateId, 4);

    private static Envelope Request(Scope? scope = null, Evidence? basis = null, Template? template = null,
        DateTimeOffset? issued = null, DateTimeOffset? expires = null) =>
        new(Contract, Purpose, scope ?? Binding(), Channel.Email, basis ?? Basis(), template ?? TemplateOf(),
            issued ?? Issued, expires ?? Expires);

    private static Progress Pending() => Progress.Pending(Request());

    private static Observation At(Progress current, DateTimeOffset? now = null) => new(current.Request.Binding,
        Contract, Purpose, current.Request.Via, current.Request.Basis, current.Request.TemplateVersion, current.Revision,
        now ?? current.ChangedAtUtc, true, false, false);

    [Fact]
    public void ExactScopePurposeChannelBasisTemplateAndTimeRemainImmutable()
    {
        var request = Request();
        Assert.Equal(Contract, request.Version);
        Assert.Equal(Purpose, request.Use);
        Assert.Equal(Binding(), request.Binding);
        Assert.Equal(Channel.Email, request.Via);
        Assert.Equal(Basis(), request.Basis);
        Assert.Equal(TemplateOf(), request.TemplateVersion);
        Assert.Equal(Issued.Ticks, request.IssuedAtUtc.Ticks);
        Assert.Equal(Expires.Ticks, request.ExpiresAtUtc.Ticks);
        var pending = Progress.Pending(request);
        Assert.Same(request, pending.Request);
        Assert.Equal(1, pending.Revision);
        Assert.Equal(StateKind.Pending, pending.State);
        Assert.Equal(0, pending.Attempts);
        Assert.Null(pending.OpenAttemptId);
        Assert.Empty(pending.Receipts);
    }

    [Fact]
    public void EmptyIdentitiesAndUnknownEnumValuesAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new Scope(Guid.Empty, Company, Controller, Recipient, Event, Invitation));
        Assert.Throws<ArgumentException>(() => new Scope(Tenant, Guid.Empty, Controller, Recipient, Event, Invitation));
        Assert.Throws<ArgumentException>(() => new Scope(Tenant, Company, Guid.Empty, Recipient, Event, Invitation));
        Assert.Throws<ArgumentException>(() => new Scope(Tenant, Company, Controller, Guid.Empty, Event, Invitation));
        Assert.Throws<ArgumentException>(() => new Scope(Tenant, Company, Controller, Recipient, Guid.Empty, Invitation));
        Assert.Throws<ArgumentException>(() => new Scope(Tenant, Company, Controller, Recipient, Event, Guid.Empty));
        Assert.Throws<ArgumentException>(() => new Evidence(Guid.Empty, 1, BasisKind.Consent, Verification.Verified));
        Assert.Throws<ArgumentException>(() => new Evidence(BasisId, 0, BasisKind.Consent, Verification.Verified));
        Assert.Throws<ArgumentException>(() => new Evidence(BasisId, -1, BasisKind.Consent, Verification.Verified));
        Assert.Throws<ArgumentException>(() => new Evidence(BasisId, 1, (BasisKind)0, Verification.Verified));
        Assert.Throws<ArgumentException>(() => new Evidence(BasisId, 1, (BasisKind)3, Verification.Verified));
        Assert.Throws<ArgumentException>(() => new Evidence(BasisId, 1, BasisKind.Consent, (Verification)2));
        Assert.Throws<ArgumentException>(() => new Template(Guid.Empty, 1));
        Assert.Throws<ArgumentException>(() => new Template(TemplateId, 0));
        Assert.Throws<ArgumentException>(() => new Envelope(Contract, Purpose, Binding(), (Channel)0, Basis(), TemplateOf(), Issued, Expires));
        Assert.Throws<ArgumentException>(() => new Envelope(Contract, Purpose, Binding(), (Channel)2, Basis(), TemplateOf(), Issued, Expires));
        Assert.Throws<ArgumentNullException>(() => new MockReceipt(null!, Receipt1, Attempt1, 1, MockResult.Succeeded));
        Assert.Throws<ArgumentException>(() => new MockReceipt(Request(), Guid.Empty, Attempt1, 1, MockResult.Succeeded));
        Assert.Throws<ArgumentException>(() => new MockReceipt(Request(), Receipt1, Guid.Empty, 1, MockResult.Succeeded));
        Assert.Throws<ArgumentException>(() => new MockReceipt(Request(), Receipt1, Attempt1, 0, MockResult.Succeeded));
        Assert.Throws<ArgumentException>(() => new MockReceipt(Request(), Receipt1, Attempt1, MaximumAttempts + 1, MockResult.Succeeded));
        Assert.Throws<ArgumentException>(() => new MockReceipt(Request(), Receipt1, Attempt1, 1, (MockResult)0));
    }

    [Theory]
    [InlineData(null, Purpose)]
    [InlineData("", Purpose)]
    [InlineData("craftos.feedback-dispatch/2", Purpose)]
    [InlineData("CRAFTOS.feedback-dispatch/1", Purpose)]
    [InlineData(Contract, null)]
    [InlineData(Contract, "")]
    [InlineData(Contract, "customer-feedback-invitation ")]
    [InlineData(Contract, "transactional")]
    public void ContractAndPurposeNeverNegotiate(string? version, string? purpose) =>
        Assert.Throws<ArgumentException>(() => new Envelope(version, purpose, Binding(), Channel.Email,
            Basis(), TemplateOf(), Issued, Expires));

    [Fact]
    public void NullObjectsAndInvalidValidityFailClosed()
    {
        Assert.Throws<ArgumentNullException>(() => new Envelope(Contract, Purpose, null!, Channel.Email, Basis(), TemplateOf(), Issued, Expires));
        Assert.Throws<ArgumentNullException>(() => new Envelope(Contract, Purpose, Binding(), Channel.Email, null!, TemplateOf(), Issued, Expires));
        Assert.Throws<ArgumentNullException>(() => new Envelope(Contract, Purpose, Binding(), Channel.Email, Basis(), null!, Issued, Expires));
        Assert.Throws<ArgumentNullException>(() => Progress.Pending(null!));
        Assert.Throws<ArgumentNullException>(() => Classify(null!, Request()));
        Assert.Throws<ArgumentNullException>(() => Classify(Request(), null!));
        Assert.Throws<ArgumentException>(() => Request(expires: Issued));
        Assert.Throws<ArgumentException>(() => Request(expires: Issued.AddTicks(-1)));
        Assert.Throws<ArgumentException>(() => Request(expires: Issued.AddDays(MaximumValidityDays).AddTicks(1)));
        Assert.Throws<ArgumentException>(() => Request(issued: Issued.ToOffset(TimeSpan.FromHours(1))));
        Assert.Throws<ArgumentException>(() => Request(expires: Expires.ToOffset(TimeSpan.FromHours(-1))));
        Assert.Throws<ArgumentException>(() => Request(issued: DateTimeOffset.MinValue));
        Assert.Throws<ArgumentException>(() => Request(expires: DateTimeOffset.MaxValue));
        Assert.Equal(MaximumValidityDays, (Request(expires: Issued.AddDays(MaximumValidityDays)).ExpiresAtUtc - Issued).Days);
        Denied(PrepareMockAttempt(null, At(Pending()), Attempt1));
        Denied(PrepareMockAttempt(Pending(), null, Attempt1));
        Denied(PrepareMockAttempt(Pending(), At(Pending()), Guid.Empty));
        Denied(RecordMockResult(null, At(Pending()), new MockReceipt(Request(), Receipt1, Attempt1, 1, MockResult.Succeeded)));
        Denied(RecordMockResult(Pending(), At(Pending()), null));
    }

    [Fact]
    public void ExactEventRepeatsAndChangedImmutableContentConflicts()
    {
        var first = Request();
        Assert.Equal(Relation.Repeat, Classify(first, Request()));
        foreach (var other in new[]
        {
            Request(new Scope(Other, Company, Controller, Recipient, Event, Invitation)),
            Request(new Scope(Tenant, Other, Controller, Recipient, Event, Invitation)),
            Request(new Scope(Tenant, Company, Other, Recipient, Event, Invitation)),
            Request(new Scope(Tenant, Company, Controller, Recipient, Other, Invitation))
        })
        {
            Assert.Equal(Relation.Distinct, Classify(first, other));
            Assert.Equal(Relation.Distinct, Classify(other, first));
        }
        foreach (var changed in new[]
        {
            Request(new Scope(Tenant, Company, Controller, Other, Event, Invitation)),
            Request(new Scope(Tenant, Company, Controller, Recipient, Event, Other)),
            Request(basis: new Evidence(Other, 3, BasisKind.Consent, Verification.Verified)),
            Request(basis: new Evidence(BasisId, 4, BasisKind.Consent, Verification.Verified)),
            Request(basis: Basis(BasisKind.ExistingCustomerException)),
            Request(basis: Basis(verified: Verification.Unverified)),
            Request(template: new Template(Other, 4)),
            Request(template: new Template(TemplateId, 5)),
            Request(issued: Issued.AddTicks(1)),
            Request(expires: Expires.AddTicks(1))
        })
        {
            Assert.Equal(Relation.Conflict, Classify(first, changed));
            Assert.Equal(Relation.Conflict, Classify(changed, first));
        }
    }

    [Theory]
    [InlineData(BasisKind.Consent)]
    [InlineData(BasisKind.ExistingCustomerException)]
    public void BasisKindAloneNeverMakesAMockAttemptEligible(BasisKind kind)
    {
        var unverified = Progress.Pending(Request(basis: Basis(kind, Verification.Unverified)));
        Denied(PrepareMockAttempt(unverified, At(unverified), Attempt1));
        Denied(PrepareMockAttempt(unverified, At(unverified) with { Basis = Basis(kind) }, Attempt1));
        var verified = Progress.Pending(Request(basis: Basis(kind)));
        Denied(PrepareMockAttempt(verified, At(verified) with { SyntheticPermit = false }, Attempt1));
        var decision = PrepareMockAttempt(verified, At(verified), Attempt1);
        Assert.Equal(DecisionKind.MockAttemptPrepared, decision.Kind);
        Assert.Equal(StateKind.MockAttemptOpen, decision.Next!.State);
        Assert.Equal(0, verified.Attempts);
    }

    [Fact]
    public void EveryObservedScopeFieldAndVersionMustMatch()
    {
        var pending = Pending();
        var obs = At(pending);
        foreach (var scope in new Scope?[]
        {
            null,
            new(Other, Company, Controller, Recipient, Event, Invitation),
            new(Tenant, Other, Controller, Recipient, Event, Invitation),
            new(Tenant, Company, Other, Recipient, Event, Invitation),
            new(Tenant, Company, Controller, Other, Event, Invitation),
            new(Tenant, Company, Controller, Recipient, Other, Invitation),
            new(Tenant, Company, Controller, Recipient, Event, Other)
        })
            Denied(PrepareMockAttempt(pending, obs with { Binding = scope }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { Version = "craftos.feedback-dispatch/2" }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { Use = "transactional" }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { Via = (Channel)0 }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { Basis = null }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { Basis = new Evidence(Other, 3, BasisKind.Consent, Verification.Verified) }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { Basis = new Evidence(BasisId, 4, BasisKind.Consent, Verification.Verified) }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { Basis = Basis(BasisKind.ExistingCustomerException) }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { Basis = Basis(verified: Verification.Unverified) }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { TemplateVersion = null }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { TemplateVersion = new Template(Other, 4) }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { TemplateVersion = new Template(TemplateId, 5) }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { CurrentRevision = 0 }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { CurrentRevision = 2 }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { Withdrawn = true }, Attempt1));
        Denied(PrepareMockAttempt(pending, obs with { Suppressed = true }, Attempt1));
    }

    [Fact]
    public void ExactExpiryAndClockBoundariesDenyWithoutStateDisclosure()
    {
        var pending = Pending();
        Assert.Equal(DecisionKind.MockAttemptPrepared, PrepareMockAttempt(pending, At(pending, Issued), Attempt1).Kind);
        Assert.Equal(DecisionKind.MockAttemptPrepared, PrepareMockAttempt(pending, At(pending, Expires.AddTicks(-1)), Attempt1).Kind);
        foreach (var time in new[] { Issued.AddTicks(-1), Expires, Expires.AddTicks(1), DateTimeOffset.MinValue,
            DateTimeOffset.MaxValue, Issued.ToOffset(TimeSpan.FromHours(1)) })
            Denied(PrepareMockAttempt(pending, At(pending, time), Attempt1));
    }

    [Fact]
    public void ExactOpenAttemptRepeatCannotCreateASecondAttempt()
    {
        var pending = Pending();
        var opened = Open(pending, Attempt1);
        Assert.Equal(1, opened.Attempts);
        Assert.Equal(2, opened.Revision);
        Assert.Equal(Attempt1, opened.OpenAttemptId);
        Assert.Empty(opened.Receipts);
        var repeated = PrepareMockAttempt(opened, At(opened), Attempt1);
        Assert.Equal(DecisionKind.Repeat, repeated.Kind);
        Assert.Same(opened, repeated.Next);
        Conflict(PrepareMockAttempt(opened, At(opened), Attempt2));
        Denied(PrepareMockAttempt(opened, At(pending), Attempt1));
        Denied(PrepareMockAttempt(opened, At(opened) with { Withdrawn = true }, Attempt1));
        Assert.Equal(0, pending.Attempts);
        Assert.Null(pending.OpenAttemptId);
    }

    [Fact]
    public void ReceiptReplayAndConflictsNeverAdvanceAnotherAttempt()
    {
        var opened = Open(Pending(), Attempt1);
        var receipt = new MockReceipt(Request(), Receipt1, Attempt1, 1, MockResult.NotSentRetryable);
        Denied(RecordMockResult(opened, At(opened), new MockReceipt(Request(), Receipt1, Attempt2, 1, MockResult.Succeeded)));
        Denied(RecordMockResult(opened, At(opened), new MockReceipt(Request(), Receipt1, Attempt1, 2, MockResult.Succeeded)));
        var recorded = Record(opened, receipt);
        Assert.Equal(StateKind.RetryEligible, recorded.State);
        Assert.Equal(3, recorded.Revision);
        Assert.Equal(1, recorded.Attempts);
        Assert.Null(recorded.OpenAttemptId);
        Assert.Equal(receipt, Assert.Single(recorded.Receipts).Receipt);
        Assert.Equal(recorded.ChangedAtUtc, recorded.Receipts[0].RecordedAtUtc);
        var repeated = RecordMockResult(recorded, At(recorded, recorded.ChangedAtUtc.AddTicks(1)),
            new MockReceipt(Request(), Receipt1, Attempt1, 1, MockResult.NotSentRetryable));
        Assert.Equal(DecisionKind.Repeat, repeated.Kind);
        Assert.Same(recorded, repeated.Next);
        Conflict(RecordMockResult(recorded, At(recorded), new MockReceipt(Request(), Receipt1, Attempt1, 1, MockResult.Succeeded)));
        Conflict(RecordMockResult(recorded, At(recorded), new MockReceipt(Request(), Receipt2, Attempt1, 1, MockResult.NotSentRetryable)));
        Denied(RecordMockResult(recorded, At(opened), receipt));
        Denied(RecordMockResult(recorded, At(recorded) with { Suppressed = true }, receipt));
        Denied(RecordMockResult(recorded, At(recorded, Expires), receipt));
        var rows = Assert.IsAssignableFrom<IList<RecordedMock>>(recorded.Receipts);
        Assert.Throws<NotSupportedException>(() => { rows[0] = new RecordedMock(receipt, Issued); });
    }

    [Fact]
    public void SameReceiptAndAttemptIdentityCannotCrossAnyEnvelopeBinding()
    {
        var original = Open(Pending(), Attempt1);
        var receipt = new MockReceipt(original.Request, Receipt1, Attempt1, 1, MockResult.NotSentRetryable);
        foreach (var request in new[]
        {
            Request(new Scope(Other, Company, Controller, Recipient, Event, Invitation)),
            Request(new Scope(Tenant, Other, Controller, Recipient, Event, Invitation)),
            Request(new Scope(Tenant, Company, Other, Recipient, Event, Invitation)),
            Request(new Scope(Tenant, Company, Controller, Other, Event, Invitation)),
            Request(new Scope(Tenant, Company, Controller, Recipient, Other, Invitation)),
            Request(new Scope(Tenant, Company, Controller, Recipient, Event, Other)),
            Request(basis: new Evidence(BasisId, 4, BasisKind.Consent, Verification.Verified)),
            Request(template: new Template(TemplateId, 5)),
            Request(issued: Issued.AddTicks(1)),
            Request(expires: Expires.AddTicks(1))
        })
        {
            var foreign = Open(Progress.Pending(request), Attempt1);
            // Both observations are locally current; only the receipt's exact
            // immutable envelope can distinguish the reused attempt ID.
            Denied(RecordMockResult(foreign, At(foreign), receipt));
            Assert.Equal(StateKind.MockAttemptOpen, foreign.State);
            Assert.Equal(1, foreign.Attempts);
            Assert.Empty(foreign.Receipts);
            var otherReceipt = new MockReceipt(request, Receipt1, Attempt1, 1, MockResult.NotSentRetryable);
            Denied(RecordMockResult(original, At(original), otherReceipt));
        }
        var recorded = Record(original, receipt);
        var foreignRequest = Request(new Scope(Tenant, Company, Controller, Other, Event, Invitation));
        // Never reveal that a matching receipt ID exists to a different
        // binding, even with a current observation of this progress.
        Denied(RecordMockResult(recorded, At(recorded),
            new MockReceipt(foreignRequest, Receipt1, Attempt1, 1, MockResult.NotSentRetryable)));
        Denied(RecordMockResult(recorded, At(recorded),
            new MockReceipt(foreignRequest, Other, Attempt1, 1, MockResult.NotSentRetryable)));
        Assert.Equal(DecisionKind.Repeat, RecordMockResult(recorded, At(recorded),
            new MockReceipt(Request(), Receipt1, Attempt1, 1, MockResult.NotSentRetryable)).Kind);
        Assert.Single(recorded.Receipts);
    }

    [Fact]
    public void OnlyDefiniteMockNotSentAllowsFreshBoundedRetry()
    {
        var first = Open(Pending(), Attempt1);
        var retry = Record(first, new MockReceipt(Request(), Receipt1, Attempt1, 1, MockResult.NotSentRetryable));
        var readyAt = retry.ChangedAtUtc.AddSeconds(RetryDelaySeconds);
        Denied(PrepareMockAttempt(retry, At(retry, readyAt.AddTicks(-1)), Attempt2));
        Denied(PrepareMockAttempt(retry, At(retry, readyAt), Attempt1));
        Denied(PrepareMockAttempt(retry, At(retry, readyAt) with { Withdrawn = true }, Attempt2));
        Denied(PrepareMockAttempt(retry, At(retry, readyAt) with { Suppressed = true }, Attempt2));
        Denied(PrepareMockAttempt(retry, At(retry, readyAt) with { SyntheticPermit = false }, Attempt2));
        Denied(PrepareMockAttempt(retry, At(retry, readyAt) with { Basis = new Evidence(BasisId, 4, BasisKind.Consent, Verification.Verified) }, Attempt2));
        Denied(PrepareMockAttempt(retry, At(retry, readyAt) with { TemplateVersion = new Template(TemplateId, 5) }, Attempt2));
        Denied(PrepareMockAttempt(retry, At(retry, Expires), Attempt2));
        var second = Open(retry, Attempt2, readyAt);
        Assert.Equal(2, second.Attempts);
        Assert.Single(second.Receipts);
        var another = Record(second, new MockReceipt(Request(), Receipt2, Attempt2, 2, MockResult.NotSentRetryable));
        var third = Open(another, Attempt3, another.ChangedAtUtc.AddSeconds(RetryDelaySeconds));
        Assert.Equal(MaximumAttempts, third.Attempts);
        var exhausted = Record(third, new MockReceipt(Request(), Receipt3, Attempt3, 3, MockResult.NotSentRetryable));
        Assert.Equal(StateKind.Exhausted, exhausted.State);
        Assert.Equal(3, exhausted.Receipts.Count);
        Denied(PrepareMockAttempt(exhausted, At(exhausted, exhausted.ChangedAtUtc.AddHours(1)), Other));
        Assert.Equal(1, retry.Attempts);
        Assert.Single(retry.Receipts);
    }

    [Theory]
    [InlineData(MockResult.Succeeded, StateKind.SucceededMock)]
    [InlineData(MockResult.Unknown, StateKind.BlockedUnknown)]
    [InlineData(MockResult.PermanentFailure, StateKind.FailedMock)]
    public void TerminalMockOutcomesNeverPermitRetry(MockResult result, StateKind state)
    {
        var opened = Open(Pending(), Attempt1);
        var receipt = new MockReceipt(Request(), Receipt1, Attempt1, 1, result);
        var terminal = Record(opened, receipt);
        Assert.Equal(state, terminal.State);
        Denied(PrepareMockAttempt(terminal, At(terminal, terminal.ChangedAtUtc.AddHours(1)), Attempt2));
        Assert.Equal(DecisionKind.Repeat, RecordMockResult(terminal, At(terminal), receipt).Kind);
        Assert.Single(terminal.Receipts);
    }

    [Fact]
    public void RevocationAndAttemptOrderingAreClassificationsNotActualConcurrency()
    {
        var pending = Pending();
        Denied(PrepareMockAttempt(pending, At(pending) with { Withdrawn = true }, Attempt1));
        var open = Open(pending, Attempt1);
        Denied(RecordMockResult(open, At(open) with { Withdrawn = true },
            new MockReceipt(Request(), Receipt1, Attempt1, 1, MockResult.Unknown)));
        Denied(PrepareMockAttempt(open, At(open) with { Withdrawn = true }, Attempt2));
        Assert.Equal(StateKind.MockAttemptOpen, open.State);
        Assert.Empty(open.Receipts);
        Assert.Equal(StateKind.Pending, pending.State);
        var unknown = Record(open, new MockReceipt(Request(), Receipt1, Attempt1, 1, MockResult.Unknown));
        Assert.Equal(StateKind.BlockedUnknown, unknown.State);
        Denied(PrepareMockAttempt(unknown, At(unknown) with { Withdrawn = true }, Attempt2));
    }

    [Fact]
    public void DiagnosticsExposeNoOpaqueIdentityOrContent()
    {
        var pending = Pending();
        var observed = At(pending);
        var open = PrepareMockAttempt(pending, observed, Attempt1);
        var receipt = new MockReceipt(Request(), Receipt1, Attempt1, 1, MockResult.Succeeded);
        var final = Record(open.Next!, receipt);
        Assert.Equal(nameof(Scope), pending.Request.Binding.ToString());
        Assert.Equal(nameof(Evidence), pending.Request.Basis.ToString());
        Assert.Equal(nameof(Template), pending.Request.TemplateVersion.ToString());
        Assert.Equal(nameof(Envelope), pending.Request.ToString());
        Assert.Equal(nameof(Observation), observed.ToString());
        Assert.Equal(nameof(Progress), pending.ToString());
        Assert.Equal(nameof(Decision), open.ToString());
        Assert.Equal(nameof(MockReceipt), receipt.ToString());
        Assert.Equal(nameof(RecordedMock), final.Receipts[0].ToString());
        var invalid = Assert.Throws<ArgumentException>(() => new Envelope("synthetic-secret", Purpose, Binding(),
            Channel.Email, Basis(), TemplateOf(), Issued, Expires));
        Assert.DoesNotContain("synthetic-secret", invalid.Message, StringComparison.Ordinal);
    }

    private static Progress Open(Progress current, Guid id, DateTimeOffset? now = null)
    {
        var decision = PrepareMockAttempt(current, At(current, now), id);
        Assert.Equal(DecisionKind.MockAttemptPrepared, decision.Kind);
        return Assert.IsType<Progress>(decision.Next);
    }

    private static Progress Record(Progress current, MockReceipt receipt)
    {
        var decision = RecordMockResult(current, At(current), receipt);
        Assert.Equal(DecisionKind.MockResultRecorded, decision.Kind);
        return Assert.IsType<Progress>(decision.Next);
    }

    private static void Denied(Decision decision)
    {
        Assert.Equal(DecisionKind.Denied, decision.Kind);
        Assert.Null(decision.Next);
    }

    private static void Conflict(Decision decision)
    {
        Assert.Equal(DecisionKind.Conflict, decision.Kind);
        Assert.Null(decision.Next);
    }
}
