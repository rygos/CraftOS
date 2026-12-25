using Xunit;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackInvitationV1;

namespace CraftOS.Host.Tests;

public sealed class FeedbackInvitationV1Tests
{
    private static readonly Guid InvitationId = new("10000000-0000-4000-8000-000000000001");
    private static readonly Guid Tenant = new("20000000-0000-4000-8000-000000000001");
    private static readonly Guid Company = new("30000000-0000-4000-8000-000000000001");
    private static readonly Guid Customer = new("40000000-0000-4000-8000-000000000001");
    private static readonly Guid SubjectId = new("50000000-0000-4000-8000-000000000001");
    private static readonly Guid Request = new("60000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = new("70000000-0000-4000-8000-000000000001");
    private static readonly DateTimeOffset Issued = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero).AddTicks(1234567);
    private static readonly DateTimeOffset Expires = Issued.AddDays(1);

    private static Scope Binding() => new(InvitationId, Tenant, Company, Customer, SubjectKind.Order, SubjectId, 3);
    private static Invitation Pending() => Invitation.Pending(Contract, Purpose, Binding(), Issued, Expires);
    private static Observation At(Invitation invitation, DateTimeOffset? now = null, ActionKind action = ActionKind.Respond) =>
        new(Binding(), invitation.Revision, now ?? Issued.AddMinutes(1), action, true);

    [Fact]
    public void ExactScopePurposeVersionAndUtcBoundsArePreserved()
    {
        var item = Pending();
        Assert.Equal(Contract, item.Version);
        Assert.Equal(Purpose, item.Use);
        Assert.Equal(Binding(), item.Binding);
        Assert.Equal(Issued.Ticks, item.IssuedAtUtc.Ticks);
        Assert.Equal(Expires.Ticks, item.ExpiresAtUtc.Ticks);
        Assert.Equal(Issued, item.LastTransitionAtUtc);
        Assert.Equal(1, item.Revision);
        Assert.Equal(StateKind.Pending, item.State);
        Assert.Null(item.Recorded);
        var completion = new Scope(InvitationId, Tenant, Company, Customer, SubjectKind.Completion, SubjectId, 3);
        Assert.NotEqual(item.Binding, completion);
        Assert.Equal(MaximumValidityDays, (Invitation.Pending(Contract, Purpose, completion, Issued,
            Issued.AddDays(MaximumValidityDays)).ExpiresAtUtc - Issued).Days);
    }

    [Fact]
    public void InvalidScopeAndMissingObjectsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => new Scope(Guid.Empty, Tenant, Company, Customer, SubjectKind.Order, SubjectId, 3));
        Assert.Throws<ArgumentException>(() => new Scope(InvitationId, Guid.Empty, Company, Customer, SubjectKind.Order, SubjectId, 3));
        Assert.Throws<ArgumentException>(() => new Scope(InvitationId, Tenant, Guid.Empty, Customer, SubjectKind.Order, SubjectId, 3));
        Assert.Throws<ArgumentException>(() => new Scope(InvitationId, Tenant, Company, Guid.Empty, SubjectKind.Order, SubjectId, 3));
        Assert.Throws<ArgumentException>(() => new Scope(InvitationId, Tenant, Company, Customer, SubjectKind.Order, Guid.Empty, 3));
        Assert.Throws<ArgumentException>(() => new Scope(InvitationId, Tenant, Company, Customer, SubjectKind.Order, SubjectId, 0));
        Assert.Throws<ArgumentException>(() => new Scope(InvitationId, Tenant, Company, Customer, SubjectKind.Order, SubjectId, -1));
        Assert.Throws<ArgumentException>(() => new Scope(InvitationId, Tenant, Company, Customer, (SubjectKind)0, SubjectId, 3));
        Assert.Throws<ArgumentException>(() => new Scope(InvitationId, Tenant, Company, Customer, (SubjectKind)3, SubjectId, 3));
        Assert.Throws<ArgumentNullException>(() => Invitation.Pending(Contract, Purpose, null!, Issued, Expires));
        Denied(Respond(null, At(Pending()), Request, Answer.Skip()));
        Denied(Respond(Pending(), null, Request, Answer.Skip()));
        Denied(Respond(Pending(), At(Pending()), Guid.Empty, Answer.Skip()));
        Denied(Respond(Pending(), At(Pending()), Request, null));
        Denied(Revoke(null, At(Pending(), action: ActionKind.Revoke)));
    }

    [Theory]
    [InlineData(null, Purpose)]
    [InlineData("", Purpose)]
    [InlineData("craftos.feedback-invitation/2", Purpose)]
    [InlineData("CRAFTOS.feedback-invitation/1", Purpose)]
    [InlineData(Contract, null)]
    [InlineData(Contract, "")]
    [InlineData(Contract, "customer-feedback ")]
    [InlineData(Contract, "session")]
    public void ContractAndPurposeNeverNegotiate(string? version, string? purpose) =>
        Assert.Throws<ArgumentException>(() => Invitation.Pending(version, purpose, Binding(), Issued, Expires));

    [Fact]
    public void InvalidValidityAndSentinelsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => Invitation.Pending(Contract, Purpose, Binding(), Issued, Issued));
        Assert.Throws<ArgumentException>(() => Invitation.Pending(Contract, Purpose, Binding(), Issued, Issued.AddTicks(-1)));
        Assert.Throws<ArgumentException>(() => Invitation.Pending(Contract, Purpose, Binding(), Issued,
            Issued.AddDays(MaximumValidityDays).AddTicks(1)));
        Assert.Throws<ArgumentException>(() => Invitation.Pending(Contract, Purpose, Binding(), Issued.ToOffset(TimeSpan.FromHours(1)), Expires));
        Assert.Throws<ArgumentException>(() => Invitation.Pending(Contract, Purpose, Binding(), Issued, Expires.ToOffset(TimeSpan.FromHours(-1))));
        Assert.Throws<ArgumentException>(() => Invitation.Pending(Contract, Purpose, Binding(), DateTimeOffset.MinValue, Issued));
        Assert.Throws<ArgumentException>(() => Invitation.Pending(Contract, Purpose, Binding(), Issued, DateTimeOffset.MaxValue));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(6)]
    [InlineData(int.MaxValue)]
    public void EveryScoreFieldRejectsOutOfRangeValues(int value)
    {
        Assert.Throws<ArgumentException>(() => Answer.Submit(value));
        Assert.Throws<ArgumentException>(() => Answer.Submit(3, quality: value));
        Assert.Throws<ArgumentException>(() => Answer.Submit(3, timeliness: value));
        Assert.Throws<ArgumentException>(() => Answer.Submit(3, communication: value));
        Assert.Throws<ArgumentException>(() => Answer.Submit(3, cleanliness: value));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("x\u0000y")]
    [InlineData("x\u0085y")]
    [InlineData("x\u202ey")]
    [InlineData("x\ue000y")]
    [InlineData("e\u0301")]
    public void InvalidOrAmbiguousTextIsRejected(string text) =>
        Assert.Throws<ArgumentException>(() => Answer.Submit(3, text: text));

    [Fact]
    public void TextUtf16AndUtf8LimitsAreStrictAndAcceptedTextIsNotRewritten()
    {
        Assert.Throws<ArgumentException>(() => Answer.Submit(3, text: new string((char)0xd800, 1)));
        Assert.Throws<ArgumentException>(() => Answer.Submit(3, text: new string((char)0xdc00, 1)));
        Assert.Throws<ArgumentException>(() => Answer.Submit(3, text: new string('a', MaximumTextUnits + 1)));
        Assert.Throws<ArgumentException>(() => Answer.Submit(3, text: new string('界', MaximumTextBytes / 3 + 1)));
        var exact = new string('界', MaximumTextBytes / 3) + "é";
        Assert.Equal(exact, Answer.Submit(3, text: exact).Text);
        var spaced = " Ämter Nord ";
        Assert.Equal(spaced, Answer.Submit(3, text: spaced).Text);
        Assert.Equal(new string('a', MaximumTextUnits), Answer.Submit(3, text: new string('a', MaximumTextUnits)).Text);
        Assert.Null(Answer.Submit(3).Text);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void EveryScoreKeepsTheSameVoluntaryExternalOption(int score)
    {
        var pending = Pending();
        var result = Respond(pending, At(pending), Request, Answer.Submit(score, quality: 1,
            timeliness: 2, communication: 4, cleanliness: 5, text: "synthetic concern"));
        Assert.Equal(OutcomeKind.Applied, result.Kind);
        var next = Assert.IsType<Invitation>(result.Next);
        Assert.Equal(StateKind.Submitted, next.State);
        var submitted = Assert.IsType<Receipt>(next.Recorded).Response;
        Assert.Equal(score, submitted.Overall);
        Assert.Equal(1, submitted.Quality);
        Assert.Equal(2, submitted.Timeliness);
        Assert.Equal(4, submitted.Communication);
        Assert.Equal(5, submitted.Cleanliness);
        Assert.True(VoluntaryExternalReviewOption);
    }

    [Fact]
    public void SkipHasNoInventedScoreOrTextAndKeepsTheSamePublicOption()
    {
        var pending = Pending();
        var response = Answer.Skip();
        Assert.True(response.IsSkip);
        Assert.Null(response.Overall);
        Assert.Null(response.Quality);
        Assert.Null(response.Timeliness);
        Assert.Null(response.Communication);
        Assert.Null(response.Cleanliness);
        Assert.Null(response.Text);
        var result = Respond(pending, At(pending), Request, response);
        Assert.Equal(OutcomeKind.Applied, result.Kind);
        Assert.Equal(StateKind.Skipped, result.Next!.State);
        Assert.True(VoluntaryExternalReviewOption);
        Assert.Equal(StateKind.Pending, pending.State);
        Assert.Null(pending.Recorded);
    }

    [Fact]
    public void RepeatRequiresExactRequestPayloadAndCurrentObservation()
    {
        var pending = Pending();
        var at = At(pending);
        var answer = Answer.Submit(3, quality: 4, text: "synthetic");
        var first = Respond(pending, at, Request, answer);
        Assert.Equal(OutcomeKind.Applied, first.Kind);
        var next = Assert.IsType<Invitation>(first.Next);
        Assert.Equal(2, next.Revision);
        var recorded = Assert.IsType<Receipt>(next.Recorded);
        Assert.Equal(at.NowUtc, recorded.RecordedAtUtc);
        Assert.Equal(Request, recorded.RequestId);
        Assert.Equal(answer, recorded.Response);
        Assert.Equal(at.NowUtc, next.LastTransitionAtUtc);
        var repeated = Respond(next, At(next, at.NowUtc.AddTicks(1)), Request,
            Answer.Submit(3, quality: 4, text: "synthetic"));
        Assert.Equal(OutcomeKind.Repeat, repeated.Kind);
        Assert.Same(next, repeated.Next);
        Conflict(Respond(next, At(next), Other, answer));
        Conflict(Respond(next, At(next), Request, Answer.Submit(4, quality: 4, text: "synthetic")));
        Conflict(Respond(next, At(next), Request, Answer.Submit(3, quality: 5, text: "synthetic")));
        Conflict(Respond(next, At(next), Request, Answer.Submit(3, quality: 4, text: "Synthetic")));
        Conflict(Respond(next, At(next), Request, Answer.Skip()));
        Denied(Respond(next, at, Request, answer));
        Denied(Respond(next, At(next, at.NowUtc.AddTicks(-1)), Request, answer));
        Denied(Respond(next, At(next, Expires), Request, answer));
        Denied(Respond(next, At(next) with { Authorized = false }, Request, answer));
    }

    [Fact]
    public void ExactSkippedRequestRepeatNeverCreatesARating()
    {
        var pending = Pending();
        var skipped = Respond(pending, At(pending), Request, Answer.Skip()).Next!;
        Assert.Equal(OutcomeKind.Repeat, Respond(skipped, At(skipped), Request, Answer.Skip()).Kind);
        Conflict(Respond(skipped, At(skipped), Request, Answer.Submit(3)));
        Conflict(Respond(skipped, At(skipped), Other, Answer.Skip()));
        Assert.Null(skipped.Recorded!.Response.Overall);
    }

    [Fact]
    public void EveryScopeDimensionAndActionMustBeCurrent()
    {
        var pending = Pending();
        var at = At(pending);
        foreach (var binding in new Scope?[]
        {
            null,
            new(Other, Tenant, Company, Customer, SubjectKind.Order, SubjectId, 3),
            new(InvitationId, Other, Company, Customer, SubjectKind.Order, SubjectId, 3),
            new(InvitationId, Tenant, Other, Customer, SubjectKind.Order, SubjectId, 3),
            new(InvitationId, Tenant, Company, Other, SubjectKind.Order, SubjectId, 3),
            new(InvitationId, Tenant, Company, Customer, SubjectKind.Completion, SubjectId, 3),
            new(InvitationId, Tenant, Company, Customer, SubjectKind.Order, Other, 3),
            new(InvitationId, Tenant, Company, Customer, SubjectKind.Order, SubjectId, 4)
        })
            Denied(Respond(pending, at with { Binding = binding }, Request, Answer.Skip()));
        Denied(Respond(pending, at with { CurrentRevision = 0 }, Request, Answer.Skip()));
        Denied(Respond(pending, at with { CurrentRevision = 2 }, Request, Answer.Skip()));
        Denied(Respond(pending, at with { Authorized = false }, Request, Answer.Skip()));
        Denied(Respond(pending, at with { Action = ActionKind.Revoke }, Request, Answer.Skip()));
        Denied(Respond(pending, at with { Action = (ActionKind)0 }, Request, Answer.Skip()));
        Denied(Revoke(pending, at));
        Denied(Revoke(pending, at with { Action = ActionKind.Revoke, Authorized = false }));
    }

    [Fact]
    public void ExpiryAndClockBoundariesFailClosedWithoutDisclosure()
    {
        var pending = Pending();
        Assert.Equal(OutcomeKind.Applied, Respond(pending, At(pending, Issued), Request, Answer.Skip()).Kind);
        Assert.Equal(OutcomeKind.Applied, Respond(pending, At(pending, Expires.AddTicks(-1)), Request, Answer.Skip()).Kind);
        foreach (var time in new[] { Issued.AddTicks(-1), Expires, Expires.AddTicks(1), DateTimeOffset.MinValue,
            DateTimeOffset.MaxValue, Issued.ToOffset(TimeSpan.FromHours(1)) })
            Denied(Respond(pending, At(pending, time), Request, Answer.Skip()));
        Denied(Revoke(pending, At(pending, Expires, ActionKind.Revoke)));
    }

    [Fact]
    public void SerializedOrderSimulationIsPureAndRevocationPreservesOriginal()
    {
        var pending = Pending();
        var noWrite = Revoke(pending, At(pending, action: ActionKind.Revoke));
        Assert.Equal(OutcomeKind.Applied, noWrite.Kind);
        var revokedFirst = Assert.IsType<Invitation>(noWrite.Next);
        Assert.Equal(StateKind.Revoked, revokedFirst.State);
        Assert.Null(revokedFirst.Recorded);
        Denied(Respond(revokedFirst, At(revokedFirst), Request, Answer.Submit(5)));
        Denied(Revoke(revokedFirst, At(revokedFirst, action: ActionKind.Revoke)));
        var submitted = Respond(pending, At(pending), Request, Answer.Submit(5)).Next!;
        var revokedAfter = Revoke(submitted, At(submitted, Issued.AddMinutes(2), ActionKind.Revoke)).Next!;
        Assert.Equal(StateKind.Revoked, revokedAfter.State);
        Assert.Equal(3, revokedAfter.Revision);
        Assert.Same(submitted.Recorded, revokedAfter.Recorded);
        Denied(Respond(revokedAfter, At(revokedAfter, Issued.AddMinutes(2)), Request, Answer.Submit(5)));
        Assert.Equal(StateKind.Submitted, submitted.State);
        Assert.Equal(StateKind.Pending, pending.State);
        Assert.True(VoluntaryExternalReviewOption);
    }

    [Fact]
    public void DiagnosticsNeverEchoScopeOrSensitiveTextAndPolicyIsNotAValidityOracle()
    {
        var pending = Pending();
        var response = Answer.Submit(1, text: "synthetic private content");
        var result = Respond(pending, At(pending), Request, response);
        Assert.Equal(nameof(Invitation), pending.ToString());
        Assert.Equal(nameof(Scope), pending.Binding.ToString());
        Assert.Equal(nameof(Observation), At(pending).ToString());
        Assert.Equal(nameof(Answer), response.ToString());
        Assert.Equal(nameof(Outcome), result.ToString());
        Assert.Equal(nameof(Receipt), result.Next!.Recorded!.ToString());
        var invalid = Assert.Throws<ArgumentException>(() => Answer.Submit(1, text: "synthetic\u0000private"));
        Assert.DoesNotContain("synthetic", invalid.Message, StringComparison.Ordinal);
        Denied(Respond(pending, At(pending) with { Authorized = false }, Request, response));
        Assert.True(VoluntaryExternalReviewOption);
    }

    private static void Denied(Outcome outcome)
    {
        Assert.Equal(OutcomeKind.Denied, outcome.Kind);
        Assert.Null(outcome.Next);
    }

    private static void Conflict(Outcome outcome)
    {
        Assert.Equal(OutcomeKind.Conflict, outcome.Kind);
        Assert.Null(outcome.Next);
    }
}
