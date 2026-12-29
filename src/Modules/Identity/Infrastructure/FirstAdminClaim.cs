namespace CraftOS.Identity;

// Proposals only. A future local adapter must independently establish the original
// operator intent, original activation possession and both factor assessments.
// Single use requires an external monotonic clock and a lock or CAS against
// the latest persisted state, including high-water and terminal transitions.
// Never reconstruct Fresh from absence or reuse an earlier snapshot on retry.
internal sealed class FirstAdminClaim
{
    internal enum Origin { Unknown, ProvenNewEmpty, Legacy, Restored, Partial }
    internal enum InstallationStatus { Unknown, NewEmpty, Pending, Restored, Legacy, Partial, Uncertain, Consumed, Expired }
    internal enum Phase { Fresh, Pending, Expired, Consumed }
    internal enum Command { Reserve = 1, Resume, FinalizeClaim }
    internal enum Proposal { Denied, OperatorReserve, OperatorResume, OperatorConsume }

    // From the operator's independent installation record, never from the claim.
    internal sealed record Freshness(Guid InstallationId, string Digest)
    {
        public override string ToString() => nameof(Freshness);
    }

    // Independently selected before accepting evidence. TargetIdentityDigest
    // binds the normalized account intent without disclosing a login name.
    internal sealed record OperatorIntent(Guid ClaimId, Guid TargetId, string TargetIdentityDigest,
        string ActivationDigest, DateTime ActivatedAt, DateTime ExpiresAt)
    {
        public override string ToString() => nameof(OperatorIntent);
    }

    internal sealed record Binding(Origin Source, Guid InstallationId, Guid ClaimId, Guid TargetId,
        string FreshnessDigest, string TargetIdentityDigest, string ActivationDigest,
        DateTime ActivatedAt, DateTime ExpiresAt)
    {
        private static bool Uuid4(Guid id) => id.Version == 4 && id.Variant is >= 8 and <= 11;
        private static bool Digest(string? value) => value is { Length: 64 } &&
            value.All(char.IsAsciiHexDigitUpper) && value.Any(c => c != '0');

        internal bool Valid => Source == Origin.ProvenNewEmpty &&
            Uuid4(InstallationId) && Uuid4(ClaimId) && Uuid4(TargetId) &&
            Digest(FreshnessDigest) && Digest(TargetIdentityDigest) && Digest(ActivationDigest) &&
            FreshnessDigest != TargetIdentityDigest && FreshnessDigest != ActivationDigest &&
            TargetIdentityDigest != ActivationDigest &&
            ActivatedAt.Kind == DateTimeKind.Utc && ActivatedAt.Ticks > 0 &&
            ExpiresAt.Kind == DateTimeKind.Utc && ActivatedAt < ExpiresAt &&
            ExpiresAt - ActivatedAt <= TimeSpan.FromMinutes(15);

        public override string ToString() => nameof(Binding);
    }

    // Independent observation at the decision instant. For is the checked
    // proposal on NewEmpty or the actual persisted pending binding on Pending.
    internal sealed record LatestInstallation(InstallationStatus Status, Binding For, DateTime CheckedAt);

    // Positive assessments from separate trusted verifiers only. These types
    // carry no credentials and cannot establish authenticity or grant access.
    internal sealed record VerifiedActivation(Binding For, DateTime VerifiedAt);
    internal sealed record VerifiedPassword(Binding For, DateTime VerifiedAt);
    internal sealed record VerifiedMfa(Binding For, DateTime VerifiedAt);

    internal Phase State { get; }
    internal Binding Original { get; }
    internal DateTime ObservedAt { get; }

    private FirstAdminClaim(Phase state, Binding original, DateTime observedAt) =>
        (State, Original, ObservedAt) = (state, original, observedAt);

    internal static FirstAdminClaim? FromNewInstallation(Freshness? expected, OperatorIntent? intent, Binding? evidence) =>
        expected is not null && intent is not null && evidence is { Valid: true } &&
        expected.InstallationId == evidence.InstallationId && expected.Digest == evidence.FreshnessDigest &&
        intent.ClaimId == evidence.ClaimId && intent.TargetId == evidence.TargetId &&
        intent.TargetIdentityDigest == evidence.TargetIdentityDigest && intent.ActivationDigest == evidence.ActivationDigest &&
        intent.ActivatedAt.Kind == DateTimeKind.Utc && intent.ActivatedAt == evidence.ActivatedAt &&
        intent.ExpiresAt.Kind == DateTimeKind.Utc && intent.ExpiresAt == evidence.ExpiresAt
            ? new(Phase.Fresh, evidence, evidence.ActivatedAt) : null;

    // DateTime equality ignores Kind. Validate every incoming binding before comparison.
    private bool Matches(Binding? other) => other is { Valid: true } && other == Original;

    private bool Current(Binding? binding, DateTime verifiedAt, DateTime now) =>
        Matches(binding) && verifiedAt.Kind == DateTimeKind.Utc && ObservedAt <= verifiedAt && verifiedAt <= now;

    // Retain Next even on denial: expiry and the UTC high-water mark must survive
    // a failed attempt. Only the proposal names an operator action, never a user.
    internal (FirstAdminClaim Next, Proposal Decision) Evaluate(Command command, LatestInstallation? latest,
        DateTime now, VerifiedActivation? activation = null, VerifiedPassword? password = null, VerifiedMfa? mfa = null)
    {
        if (State is Phase.Expired or Phase.Consumed || now.Kind != DateTimeKind.Utc || now < ObservedAt)
            return (this, Proposal.Denied);
        if (now >= Original.ExpiresAt)
            return (new(Phase.Expired, Original, now), Proposal.Denied);

        if (latest is null || latest.CheckedAt.Kind != DateTimeKind.Utc || latest.CheckedAt != now || !Matches(latest.For))
            return (new(State, Original, now), Proposal.Denied);

        if (State == Phase.Fresh && latest.Status == InstallationStatus.NewEmpty && command == Command.Reserve &&
            activation is null && password is null && mfa is null)
            return (new(Phase.Pending, Original, now), Proposal.OperatorReserve);

        if (State == Phase.Pending && latest.Status == InstallationStatus.Pending &&
            activation is not null && Current(activation.For, activation.VerifiedAt, now))
        {
            if (command == Command.Resume && password is null && mfa is null)
                return (new(Phase.Pending, Original, now), Proposal.OperatorResume);
            if (command == Command.FinalizeClaim &&
                password is not null && Current(password.For, password.VerifiedAt, now) &&
                mfa is not null && Current(mfa.For, mfa.VerifiedAt, now))
                return (new(Phase.Consumed, Original, now), Proposal.OperatorConsume);
        }
        return (new(State, Original, now), Proposal.Denied);
    }
}
