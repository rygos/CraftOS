using System.Globalization;
using System.Text;

namespace CraftOS.CustomerPortal.Contracts.V1;

// Pure source-only contract. Observations must come from a separately authorized
// caller; constructing these values does not establish access to a customer or
// permission to issue, redeem, store or transmit an invitation.
public static class FeedbackInvitationV1
{
    public const string Contract = "craftos.feedback-invitation/1";
    public const string Purpose = "customer-feedback";
    public const int MaximumValidityDays = 30; // bounded synthetic contract, not an issuance default
    public const int MaximumTextUnits = 800;
    public const int MaximumTextBytes = 2048;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public enum SubjectKind { Order = 1, Completion = 2 }
    public enum StateKind { Pending, Submitted, Skipped, Revoked }
    public enum ActionKind { Respond = 1, Revoke = 2 }
    public enum OutcomeKind { Denied, Applied, Repeat, Conflict }

    public sealed record Scope
    {
        public Guid InvitationId { get; }
        public Guid TenantId { get; }
        public Guid CompanyId { get; }
        public Guid CustomerId { get; }
        public SubjectKind Subject { get; }
        public Guid SubjectId { get; }
        public long SubjectRevision { get; }

        public Scope(Guid invitationId, Guid tenantId, Guid companyId, Guid customerId,
            SubjectKind subject, Guid subjectId, long subjectRevision)
        {
            if (invitationId == Guid.Empty || tenantId == Guid.Empty || companyId == Guid.Empty ||
                customerId == Guid.Empty || subjectId == Guid.Empty || subjectRevision <= 0 ||
                subject is not (SubjectKind.Order or SubjectKind.Completion))
                throw new ArgumentException("Invalid invitation scope.");
            InvitationId = invitationId;
            TenantId = tenantId;
            CompanyId = companyId;
            CustomerId = customerId;
            Subject = subject;
            SubjectId = subjectId;
            SubjectRevision = subjectRevision;
        }

        public override string ToString() => nameof(Scope);
    }

    // Fixed optional criterion fields; no arbitrary names, duplicate criteria
    // or unvalidated dictionaries. Text is potentially sensitive: never log it.
    public sealed record Answer
    {
        public bool IsSkip { get; }
        public int? Overall { get; }
        public int? Quality { get; }
        public int? Timeliness { get; }
        public int? Communication { get; }
        public int? Cleanliness { get; }
        public string? Text { get; }

        private Answer(bool skip, int? overall, int? quality, int? timeliness,
            int? communication, int? cleanliness, string? text)
        {
            IsSkip = skip;
            Overall = overall;
            Quality = quality;
            Timeliness = timeliness;
            Communication = communication;
            Cleanliness = cleanliness;
            Text = text;
        }

        public static Answer Submit(int overall, int? quality = null, int? timeliness = null,
            int? communication = null, int? cleanliness = null, string? text = null)
        {
            if (overall is < 1 or > 5 || !ValidScore(quality) || !ValidScore(timeliness) ||
                !ValidScore(communication) || !ValidScore(cleanliness) || !ValidText(text))
                throw new ArgumentException("Invalid feedback response.");
            return new(false, overall, quality, timeliness, communication, cleanliness, text);
        }

        public static Answer Skip() => new(true, null, null, null, null, null, null);

        public override string ToString() => nameof(Answer);
    }

    public sealed record Receipt
    {
        public Guid RequestId { get; }
        public Answer Response { get; }
        public DateTimeOffset RecordedAtUtc { get; }

        internal Receipt(Guid requestId, Answer response, DateTimeOffset recordedAtUtc)
        {
            RequestId = requestId;
            Response = response;
            RecordedAtUtc = recordedAtUtc;
        }

        public override string ToString() => nameof(Receipt);
    }

    // The source model is not a token or a persisted row. No clock or entropy
    // source is consulted here. The original response remains immutable on revoke.
    public sealed class Invitation
    {
        public string Version => Contract;
        public string Use => Purpose;
        public Scope Binding { get; }
        public DateTimeOffset IssuedAtUtc { get; }
        public DateTimeOffset ExpiresAtUtc { get; }
        public DateTimeOffset LastTransitionAtUtc { get; }
        public long Revision { get; }
        public StateKind State { get; }
        public Receipt? Recorded { get; }

        private Invitation(Scope binding, DateTimeOffset issued, DateTimeOffset expires,
            DateTimeOffset changed, long revision, StateKind state, Receipt? recorded)
        {
            Binding = binding;
            IssuedAtUtc = issued;
            ExpiresAtUtc = expires;
            LastTransitionAtUtc = changed;
            Revision = revision;
            State = state;
            Recorded = recorded;
        }

        public static Invitation Pending(string? version, string? purpose, Scope binding,
            DateTimeOffset issuedAtUtc, DateTimeOffset expiresAtUtc)
        {
            if (!StringComparer.Ordinal.Equals(version, Contract) ||
                !StringComparer.Ordinal.Equals(purpose, Purpose))
                throw new ArgumentException("Unsupported invitation contract.");
            ArgumentNullException.ThrowIfNull(binding);
            if (!ValidTime(issuedAtUtc) || !ValidTime(expiresAtUtc) ||
                expiresAtUtc <= issuedAtUtc || expiresAtUtc - issuedAtUtc > TimeSpan.FromDays(MaximumValidityDays))
                throw new ArgumentException("Invalid invitation validity.");
            return new(binding, issuedAtUtc, expiresAtUtc, issuedAtUtc, 1, StateKind.Pending, null);
        }

        internal Invitation Change(DateTimeOffset now, StateKind state, Receipt? recorded) =>
            new(Binding, IssuedAtUtc, ExpiresAtUtc, now, checked(Revision + 1), state, recorded);

        public override string ToString() => nameof(Invitation);
    }

    // This is an input to a pure classifier, not an authorization proof. A later
    // adapter must independently check the exact action, scope, revision and
    // current trusted server time after acquiring the persisted row lock.
    public sealed record Observation(Scope? Binding, long CurrentRevision, DateTimeOffset NowUtc,
        ActionKind Action, bool Authorized)
    {
        public override string ToString() => nameof(Observation);
    }

    public sealed record Outcome(OutcomeKind Kind, Invitation? Next)
    {
        public override string ToString() => nameof(Outcome);
    }

    public static Outcome Respond(Invitation? current, Observation? observed, Guid requestId, Answer? response)
    {
        if (!Current(current, observed, ActionKind.Respond) || requestId == Guid.Empty || response is null)
            return Denied();
        var invitation = current!;
        if (invitation.State == StateKind.Revoked) return Denied();
        if (invitation.Recorded is { } recorded)
        {
            if (recorded.RequestId == requestId && recorded.Response == response)
                return new(OutcomeKind.Repeat, invitation);
            return new(OutcomeKind.Conflict, null);
        }
        if (invitation.State != StateKind.Pending) return Denied();
        var now = observed!.NowUtc;
        return new(OutcomeKind.Applied, invitation.Change(now,
            response.IsSkip ? StateKind.Skipped : StateKind.Submitted, new Receipt(requestId, response, now)));
    }

    public static Outcome Revoke(Invitation? current, Observation? observed)
    {
        if (!Current(current, observed, ActionKind.Revoke)) return Denied();
        var invitation = current!;
        if (invitation.State == StateKind.Revoked) return Denied();
        return new(OutcomeKind.Applied, invitation.Change(observed!.NowUtc, StateKind.Revoked, invitation.Recorded));
    }

    // Public, content-independent policy only. The optional external destination
    // must be separately approved and configured equally for everyone. This
    // policy neither discloses an invitation's state nor provides a URL.
    public static bool VoluntaryExternalReviewOption => true;

    private static Outcome Denied() => new(OutcomeKind.Denied, null);

    private static bool Current(Invitation? invitation, Observation? observed, ActionKind action) =>
        invitation is not null && observed is not null && observed.Authorized &&
        observed.Action == action && observed.Binding == invitation.Binding &&
        observed.CurrentRevision == invitation.Revision && ValidTime(observed.NowUtc) &&
        observed.NowUtc >= invitation.LastTransitionAtUtc && observed.NowUtc < invitation.ExpiresAtUtc;

    private static bool ValidTime(DateTimeOffset value) => value.Offset == TimeSpan.Zero &&
        value != DateTimeOffset.MinValue && value != DateTimeOffset.MaxValue;

    private static bool ValidScore(int? value) => value is null or >= 1 and <= 5;

    private static bool ValidText(string? value)
    {
        if (value is null) return true;
        if (value.Length is 0 or > MaximumTextUnits || string.IsNullOrWhiteSpace(value)) return false;
        try
        {
            if (StrictUtf8.GetByteCount(value) > MaximumTextBytes || !value.IsNormalized(NormalizationForm.FormC))
                return false;
        }
        catch (EncoderFallbackException) { return false; }
        foreach (var rune in value.EnumerateRunes())
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate)
                return false;
        return true;
    }
}
