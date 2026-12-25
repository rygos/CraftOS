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

    // Identity-only handle: no binding, digest or serialization contract.
    public sealed class Reservation
    {
        internal Reservation() { }
        public override string ToString() => nameof(Reservation);
    }

    private enum State { Reserved, Pending, Attempted, Invalid }
    private sealed class Entry(Binding binding, byte[] digest, DateTimeOffset now, long stamp, Reservation reservation)
    {
        internal readonly Binding Binding = binding;
        internal readonly byte[] Digest = digest;
        internal readonly long Started = stamp;
        internal readonly TimeSpan Remaining = binding.ExpiresAtUtc - now;
        internal readonly Reservation Reservation = reservation;
        internal State Status = State.Reserved;
        internal Guid RequestId;
        internal byte[]? Fingerprint;
        internal Disposition Outcome;
        internal DateTimeOffset RecordedAt;
    }

    private readonly object gate = new();
    private readonly Dictionary<Guid, Entry> entries = new();
    private readonly HashSet<string> issuedDigests = new(StringComparer.Ordinal);
    private readonly HashSet<(Guid Tenant, Guid Grant)> retiredReleases = new();
    private readonly TimeProvider clock;
    private readonly int capacity;
    private readonly long frequency;
    private bool sealedProcess;
    private bool observedClock;
    private DateTimeOffset lastUtc;
    private long lastStamp;

    public FeedbackProcessValidityV1(TimeProvider clock, int capacity = MaximumEntries)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (capacity is < 1 or > MaximumEntries)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        this.clock = clock;
        this.capacity = capacity;
        try
        {
            frequency = clock.TimestampFrequency;
            sealedProcess = frequency <= 0;
        }
        catch (Exception)
        {
            sealedProcess = true;
        }
    }

    // Reserve capacity BEFORE trying the fresh durable issuance, under the
    // exact current release/actor checks and parent/invitation lock order.
    // Reservation itself grants no use. Its exact ID/digest is never reusable,
    // including failed or uncertain issuance. Do not hydrate from storage.
    public Reservation? ReserveFresh(Binding? binding, ReadOnlySpan<byte> digest, bool currentAuthorized)
    {
        if (!currentAuthorized || binding is not { Valid: true } || digest.Length != DigestBytes)
            return null;
        var snapshot = digest.ToArray();
        lock (gate)
        {
            if (!TryReadClock(out var now, out var stamp) || entries.Count >= capacity ||
                entries.ContainsKey(binding.InvitationId) || now < binding.IssuedAtUtc ||
                now >= binding.ExpiresAtUtc)
                return null;
            var digestKey = Convert.ToHexString(snapshot);
            var release = binding.ReleaseScope!;
            if (issuedDigests.Contains(digestKey) || retiredReleases.Contains((release.TenantId, release.GrantId)))
                return null;

            // Reserved invitations and attempted first uses also occupy the
            // exact release. No conflicting tuple under the same grant.
            foreach (var existing in entries.Values)
            {
                var previous = existing.Binding.ReleaseScope!;
                if (previous.TenantId == release.TenantId && previous.GrantId == release.GrantId &&
                    (previous != release || IsCurrent(existing, now, stamp)))
                    return null;
            }

            var reservation = new Reservation();
            entries.Add(binding.InvitationId, new Entry(binding, snapshot, now, stamp, reservation));
            issuedDigests.Add(digestKey);
            return reservation;
        }
    }

    // Only the exact process-local reservation can be confirmed once, after
    // the adapter has verified this precise newly committed durable issuance.
    // Rejected or unknown commit must call with false and burn the reservation.
    // Never return the bearer without true; no retry or restoration of a handle.
    public bool ConfirmCommittedFresh(Reservation? reservation, Binding? binding,
        ReadOnlySpan<byte> digest, bool confirmedFreshIssuance)
    {
        if (reservation is null || digest.Length != DigestBytes) return false;
        var snapshot = digest.ToArray();
        lock (gate)
        {
            if (!TryFind(binding, snapshot, out var entry) ||
                !ReferenceEquals(entry.Reservation, reservation) || entry.Status != State.Reserved)
                return false;
            if (!confirmedFreshIssuance || !ReadCurrent(entry, out _))
            {
                entry.Status = State.Invalid;
                return false;
            }
            entry.Status = State.Pending;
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
        if (!currentAuthorizedPending || digest.Length != DigestBytes ||
            !ValidReceipt(requestId, fingerprint, outcome, recordedAtUtc))
            return false;
        var digestCopy = digest.ToArray();
        var copy = fingerprint.ToArray();
        lock (gate)
        {
            if (!TryFind(binding, digestCopy, out var entry) || entry.Status != State.Pending ||
                !ReadCurrent(entry, out var now) || recordedAtUtc < entry.Binding.IssuedAtUtc ||
                recordedAtUtc > now || recordedAtUtc >= entry.Binding.ExpiresAtUtc)
                return false;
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
        if (!currentReceiptVerified || digest.Length != DigestBytes ||
            !ValidReceipt(durableRequestId, durableFingerprint, durableOutcome, durableRecordedAtUtc) ||
            requestId != durableRequestId || requestedOutcome != durableOutcome ||
            requestedFingerprint.Length != DigestBytes)
            return false;
        var digestCopy = digest.ToArray();
        var requested = requestedFingerprint.ToArray();
        var durable = durableFingerprint.ToArray();
        if (!CryptographicOperations.FixedTimeEquals(requested, durable)) return false;
        lock (gate)
        {
            if (!TryFind(binding, digestCopy, out var entry) || entry.Status != State.Attempted ||
                !ReadCurrent(entry, out _) || entry.RequestId != durableRequestId ||
                entry.Outcome != durableOutcome || entry.RecordedAt != durableRecordedAtUtc ||
                !CryptographicOperations.FixedTimeEquals(entry.Fingerprint!, durable))
                return false;
            return true;
        }
    }

    // Staff revocation and release withdrawal require separate current authority
    // and the same adapter lock order before any durable state change. Unknown
    // durable result leaves the local attempt invalid, not re-opened.
    public bool RetireForRevocation(Binding? binding, ReadOnlySpan<byte> digest, bool currentAuthorized)
    {
        if (!currentAuthorized || digest.Length != DigestBytes) return false;
        var snapshot = digest.ToArray();
        lock (gate)
        {
            if (!TryFind(binding, snapshot, out var entry) || entry.Status == State.Invalid)
                return false;
            entry.Status = State.Invalid;
            return true;
        }
    }

    // Withdrawal of the parent release generation is permanent, even before
    // any invitation exists. If the bounded tombstone budget cannot represent
    // another grant, seal the entire process rather than forgetting history.
    public void RetireRelease(Release? release, bool currentAuthorized)
    {
        if (!currentAuthorized || release is not { Valid: true }) return;
        lock (gate)
        {
            var key = (Tenant: release.TenantId, Grant: release.GrantId);
            if (!retiredReleases.Contains(key))
            {
                if (retiredReleases.Count >= capacity) sealedProcess = true;
                else retiredReleases.Add(key);
            }
            foreach (var entry in entries.Values)
                if (entry.Binding.ReleaseScope is { } previous &&
                    previous.TenantId == key.Tenant && previous.GrantId == key.Grant)
                    entry.Status = State.Invalid;
        }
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
        // Exact integer comparison avoids elapsed-duration floating point
        // rounding or overflowing a long timestamp subtraction.
        var elapsed = (Int128)stamp - entry.Started;
        if (sealedProcess || entry.Status == State.Invalid || now >= entry.Binding.ExpiresAtUtc ||
            elapsed < 0 || elapsed * TimeSpan.TicksPerSecond >= (Int128)entry.Remaining.Ticks * frequency)
        {
            entry.Status = State.Invalid;
            return false;
        }
        return true;
    }

    // Global process observation: uncertainty seen during a different valid
    // registration must never be forgotten when an older link is later used.
    private bool TryReadClock(out DateTimeOffset now, out long stamp)
    {
        now = default;
        stamp = default;
        if (sealedProcess) return false;
        try
        {
            if (clock.TimestampFrequency != frequency)
            {
                sealedProcess = true;
                return false;
            }
            stamp = clock.GetTimestamp();
            now = clock.GetUtcNow();
            if (!ValidUtc(now) || (observedClock && (now < lastUtc || stamp < lastStamp)))
            {
                sealedProcess = true;
                return false;
            }
            observedClock = true;
            lastUtc = now;
            lastStamp = stamp;
            return true;
        }
        catch (Exception)
        {
            // Clock unavailability never extends any registered link's life.
            sealedProcess = true;
            return false;
        }
    }

    private static bool ValidReceipt(Guid requestId, ReadOnlySpan<byte> fingerprint, Disposition outcome,
        DateTimeOffset recordedAt) => requestId != Guid.Empty && fingerprint.Length == DigestBytes &&
        outcome is Disposition.Stars or Disposition.Skip && ValidUtc(recordedAt);

    private static bool ValidUtc(DateTimeOffset value) => value.Offset == TimeSpan.Zero &&
        value != DateTimeOffset.MinValue && value != DateTimeOffset.MaxValue;
}
