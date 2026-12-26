using System.Security.Cryptography;
using CraftOS.CustomerPortal.Contracts.V1;
using static CraftOS.CustomerPortal.Contracts.V1.FeedbackProcessValidityV1;

namespace CraftOS.CustomerPortal;

// Unregistered. One per server process, never per request. The bounded index
// only resolves a locally confirmed digest to a binding. The reviewed validity
// guard makes every admission decision, including clock and monotonic expiry.
// There is deliberately no restore, database lookup by digest or token DTO.
internal sealed class FeedbackLinkProcess(TimeProvider clock, int capacity = MaximumEntries)
{
    private sealed class Local(Binding binding, byte[] digest)
    {
        internal readonly Binding Binding = binding;
        internal readonly byte[] Digest = digest;
        internal bool Confirmed;
    }

    private readonly object sync = new();
    private readonly Dictionary<Guid, Local> local = [];
    private readonly FeedbackProcessValidityV1 validity = new(clock, capacity);

    internal Reservation? Reserve(Binding binding, byte[] digest)
    {
        lock (sync)
        {
            var reservation = validity.ReserveFresh(binding, digest, currentAuthorized: true);
            if (reservation is not null)
                local.Add(binding.InvitationId, new(binding, digest.ToArray()));
            return reservation;
        }
    }

    internal bool Confirm(Reservation reservation, Binding binding, byte[] digest, bool committed)
    {
        lock (sync)
        {
            if (!validity.ConfirmCommittedFresh(reservation, binding, digest, committed)) return false;
            local[binding.InvitationId].Confirmed = true;
            return true;
        }
    }

    internal Binding? Resolve(byte[] digest)
    {
        if (digest.Length != DigestBytes) return null;
        lock (sync)
        {
            foreach (var entry in local.Values)
                if (entry.Confirmed && CryptographicOperations.FixedTimeEquals(entry.Digest, digest))
                    return entry.Binding;
            return null;
        }
    }

    internal void RetireInvitation(Release release, Guid invitation)
    {
        lock (sync)
        {
            // A previous process may have issued it. Still append the durable
            // revocation, never manufacture a current admission from storage.
            if (!local.TryGetValue(invitation, out var entry) || entry.Binding.ReleaseScope != release) return;
            entry.Confirmed = false;
            validity.RetireForRevocation(entry.Binding, entry.Digest, currentAuthorized: true);
        }
    }

    internal void RetireRelease(Release release)
    {
        lock (sync)
        {
            validity.RetireRelease(release, currentAuthorized: true);
            foreach (var entry in local.Values)
                if (entry.Binding.ReleaseScope == release) entry.Confirmed = false;
        }
    }

    internal bool RetireForCommit(Binding binding, byte[] digest, Guid request, byte[] fingerprint,
        Disposition outcome, DateTimeOffset at) =>
        validity.TryRetireForCommit(binding, digest, request, fingerprint, outcome, at, currentAuthorizedPending: true);

    internal bool CanRepeat(Binding binding, byte[] digest, Guid request, byte[] fingerprint, Disposition outcome,
        Guid storedRequest, byte[] storedFingerprint, Disposition storedOutcome, DateTimeOffset at) =>
        validity.CanRepeat(binding, digest, request, fingerprint, outcome, storedRequest, storedFingerprint,
            storedOutcome, at, currentReceiptVerified: true);
}
