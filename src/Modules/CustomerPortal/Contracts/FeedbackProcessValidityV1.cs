using System.Security.Cryptography;

namespace CraftOS.CustomerPortal.Contracts.V1;

// Unregistered, process-local admission foundation only. Inputs are observations
// from a future trusted adapter, not authentication or database authority.
public sealed class FeedbackProcessValidityV1
{
    public const int MaximumEntries = 4096;
    public const int DigestBytes = 32;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(168);

    public sealed record Release(Guid TenantId, Guid GrantId, Guid CompanyId, Guid CustomerId, Guid OrderId)
    {
        internal bool Valid => TenantId != Guid.Empty && GrantId != Guid.Empty &&
            CompanyId != Guid.Empty && CustomerId != Guid.Empty && OrderId != Guid.Empty;
        public override string ToString() => nameof(Release);
    }

    // Grant ID identifies the immutable release generation. An order ID alone
    // is not a release, and no inferred order revision substitutes for it.
    public sealed record Binding(Release? ReleaseScope, Guid InvitationId, Guid IssuerId, Guid IssuerMembershipId,
        DateTimeOffset IssuedAtUtc, DateTimeOffset ExpiresAtUtc)
    {
        internal bool Valid => ReleaseScope is { Valid: true } && InvitationId != Guid.Empty &&
            IssuerId != Guid.Empty && IssuerMembershipId != Guid.Empty &&
            ValidUtc(IssuedAtUtc) && ValidUtc(ExpiresAtUtc) &&
            ExpiresAtUtc - IssuedAtUtc == Lifetime;
        public override string ToString() => nameof(Binding);
    }

    public enum Disposition { Stars = 1, Skip = 2 }

    private enum State { Pending, Attempted, Invalid }
    private sealed class Entry(Binding binding, byte[] digest, DateTimeOffset now, long stamp)
    {
        internal readonly Binding Binding = binding;
        internal readonly byte[] Digest = digest;
        internal readonly long Started = stamp;
        internal readonly TimeSpan Remaining = binding.ExpiresAtUtc - now;
        internal DateTimeOffset LastUtc = now;
        internal long LastStamp = stamp;
        internal State Status;
        internal Guid RequestId;
        internal byte[]? Fingerprint;
        internal Disposition Outcome;
        internal DateTimeOffset RecordedAt;
    }

    private readonly object gate = new();
    private readonly Dictionary<Guid, Entry> entries = new();
    private readonly HashSet<string> issuedDigests = new(StringComparer.Ordinal);
    private readonly TimeProvider clock;
    private readonly int capacity;

    public FeedbackProcessValidityV1(TimeProvider clock, int capacity = MaximumEntries)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (capacity is < 1 or > MaximumEntries || clock.TimestampFrequency <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        this.clock = clock;
        this.capacity = capacity;
    }

    // Call only AFTER confirming a freshly authored durable issuance under the
    // exact current release/actor checks, before returning its bearer to staff.
    // Unknown commit, restored rows, and ordinary reads never register a link.
    // A restart constructs a new, empty instance; do not hydrate from storage.
    public bool RegisterCommittedFresh(Binding? binding, ReadOnlySpan<byte> digest, bool confirmedFreshIssuance)
    {
        if (!confirmedFreshIssuance || binding is not { Valid: true } || digest.Length != DigestBytes)
            return false;
        lock (gate)
        {
            if (entries.Count >= capacity || entries.ContainsKey(binding.InvitationId))
                return false;
            var digestKey = Convert.ToHexString(digest);
            if (issuedDigests.Contains(digestKey) || !TryReadClock(out var now, out var stamp) ||
                now < binding.IssuedAtUtc || now >= binding.ExpiresAtUtc)
                return false;

            // Do not admit a second live invitation for the same release.
            // Replacement after retirement still requires a separately checked
            // fresh durable issuance and immutable historical policy.
            var release = binding.ReleaseScope!;
            foreach (var existing in entries.Values)
            {
                var previous = existing.Binding.ReleaseScope!;
                if (previous.TenantId == release.TenantId && previous.GrantId == release.GrantId &&
                    (previous != release || (existing.Status != State.Invalid && IsCurrent(existing, now, stamp))))
                    return false;
            }

            var entry = new Entry(binding, digest.ToArray(), now, stamp);
            entries.Add(binding.InvitationId, entry);
            issuedDigests.Add(digestKey);
            return true;
        }
    }

    // Called with the exact current authorized pending durable observation
    // while the future adapter holds the parent/release then invitation lock.
    // A true result reserves no rating: it irrevocably burns local first-use
    // BEFORE the separate durable transaction is attempted. No undo method.
    public bool TryRetireForCommit(Binding? binding, ReadOnlySpan<byte> digest, Guid requestId,
        ReadOnlySpan<byte> fingerprint, Disposition outcome, DateTimeOffset recordedAtUtc,
        bool currentAuthorizedPending)
    {
        if (!currentAuthorizedPending || !ValidReceipt(requestId, fingerprint, outcome, recordedAtUtc))
            return false;
        lock (gate)
        {
            if (!TryFind(binding, digest, out var entry) || entry.Status != State.Pending ||
                !ReadCurrent(entry, out var now) || recordedAtUtc < entry.Binding.IssuedAtUtc ||
                recordedAtUtc > now || recordedAtUtc >= entry.Binding.ExpiresAtUtc)
                return false;
            var copy = fingerprint.ToArray();
            entry.Status = State.Attempted;
            entry.RequestId = requestId;
            entry.Fingerprint = copy;
            entry.Outcome = outcome;
            entry.RecordedAt = recordedAtUtc;
            return true;
        }
    }

    // The adapter must supply the actual, exact immutable CURRENT durable
    // receipt and independently recheck scope, rights and canonical rating
    // on every repeat. Missing/unknown/rolled-back receipt is never a repeat.
    // Input fingerprint/outcome must also match the newly requested response.
    // A true result only permits a neutral repeat; never a second write.
    public bool CanRepeat(Binding? binding, ReadOnlySpan<byte> digest, Guid requestId,
        ReadOnlySpan<byte> requestedFingerprint, Disposition requestedOutcome,
        Guid durableRequestId, ReadOnlySpan<byte> durableFingerprint, Disposition durableOutcome,
        DateTimeOffset durableRecordedAtUtc, bool currentReceiptVerified)
    {
        if (!currentReceiptVerified ||
            !ValidReceipt(durableRequestId, durableFingerprint, durableOutcome, durableRecordedAtUtc) ||
            requestId != durableRequestId || requestedOutcome != durableOutcome ||
            requestedFingerprint.Length != DigestBytes ||
            !CryptographicOperations.FixedTimeEquals(requestedFingerprint, durableFingerprint))
            return false;
        lock (gate)
        {
            if (!TryFind(binding, digest, out var entry) || entry.Status != State.Attempted ||
                !ReadCurrent(entry, out _) || entry.RequestId != durableRequestId ||
                entry.Outcome != durableOutcome || entry.RecordedAt != durableRecordedAtUtc ||
                !CryptographicOperations.FixedTimeEquals(entry.Fingerprint!, durableFingerprint))
                return false;
            return true;
        }
    }

    // Staff revocation and release withdrawal require separate current authority
    // and the same adapter lock order before any durable state change. Unknown
    // durable result leaves the local attempt invalid, not re-opened.
    public bool RetireForRevocation(Binding? binding, ReadOnlySpan<byte> digest, bool currentAuthorized)
    {
        if (!currentAuthorized) return false;
        lock (gate)
        {
            if (!TryFind(binding, digest, out var entry) || entry.Status == State.Invalid)
                return false;
            entry.Status = State.Invalid;
            return true;
        }
    }

    public void RetireRelease(Release? release, bool currentAuthorized)
    {
        if (!currentAuthorized || release is not { Valid: true }) return;
        lock (gate)
            foreach (var entry in entries.Values)
                if (entry.Binding.ReleaseScope == release)
                    entry.Status = State.Invalid;
    }

    private bool TryFind(Binding? binding, ReadOnlySpan<byte> digest, out Entry entry)
    {
        entry = null!;
        if (binding is not { Valid: true } || digest.Length != DigestBytes ||
            !entries.TryGetValue(binding.InvitationId, out var found) || found.Binding != binding ||
            !CryptographicOperations.FixedTimeEquals(found.Digest, digest))
            return false;
        entry = found;
        return true;
    }

    private bool ReadCurrent(Entry entry, out DateTimeOffset now)
    {
        if (TryReadClock(out now, out var stamp) && IsCurrent(entry, now, stamp))
            return true;
        entry.Status = State.Invalid;
        return false;
    }

    private bool IsCurrent(Entry entry, DateTimeOffset now, long stamp)
    {
        // Both elapsed duration and UTC must remain inside the original
        // half-open window; a backwards observation or expiry seals forever.
        if (entry.Status == State.Invalid || now < entry.LastUtc || now >= entry.Binding.ExpiresAtUtc ||
            stamp < entry.LastStamp)
        {
            entry.Status = State.Invalid;
            return false;
        }
        try
        {
            var elapsed = clock.GetElapsedTime(entry.Started, stamp);
            if (elapsed < TimeSpan.Zero || elapsed >= entry.Remaining)
            {
                entry.Status = State.Invalid;
                return false;
            }
        }
        catch (OverflowException)
        {
            entry.Status = State.Invalid;
            return false;
        }
        entry.LastUtc = now;
        entry.LastStamp = stamp;
        return true;
    }

    private bool TryReadClock(out DateTimeOffset now, out long stamp)
    {
        now = default;
        stamp = default;
        try
        {
            stamp = clock.GetTimestamp();
            now = clock.GetUtcNow();
            return ValidUtc(now);
        }
        catch (Exception)
        {
            // Clock unavailability never extends a link's life.
            return false;
        }
    }

    private static bool ValidReceipt(Guid requestId, ReadOnlySpan<byte> fingerprint, Disposition outcome,
        DateTimeOffset recordedAt) => requestId != Guid.Empty && fingerprint.Length == DigestBytes &&
        outcome is Disposition.Stars or Disposition.Skip && ValidUtc(recordedAt);

    private static bool ValidUtc(DateTimeOffset value) => value.Offset == TimeSpan.Zero &&
        value != DateTimeOffset.MinValue && value != DateTimeOffset.MaxValue;
}
