using CraftOS.Documents.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Documents;

// Isolated, private read-only work for an already released original. The
// future adapter must derive the exact current reservation, marker, DMS
// rows and authority under locks, release locks for object I/O, then obtain
// fresh exact current authority/rows again before the final pure decision.
// No public download, new scan, write, grant, link insertion or receipt
// creation occurs here. The verified bytes never leave this work item.
internal sealed class MediaLinkReadback
{
    private readonly MediaReservation reservation;
    private readonly MediaAcceptanceAuthority authority;
    private readonly MediaDmsEvidence evidence;
    private readonly MediaCommittedLink? committed;
    private readonly DateTimeOffset observedAt;
    private readonly MediaStoredObject? stored;
    private int consumed;

    private MediaLinkReadback(MediaReservation reservation, MediaAcceptanceAuthority authority,
        DateTimeOffset observedAt, MediaDmsEvidence evidence, MediaCommittedLink? committed,
        MediaStoredObject? stored = null)
    {
        this.reservation = reservation;
        this.authority = authority;
        this.observedAt = observedAt;
        this.evidence = evidence;
        this.committed = committed;
        this.stored = stored;
    }

    internal static MediaLinkReadback Prepare(MediaReservation reservation, MediaAcceptanceAuthority authority,
        DateTimeOffset now, MediaDmsEvidence evidence, MediaCommittedLink? committed = null)
    {
        MediaAcceptance.CheckReadyReadback(reservation, authority, now, evidence, committed);
        // Ready evidence has no quarantine bytes. The exact immutable
        // metadata/receipt snapshot is retained, not an access capability.
        return new(reservation, authority, now, evidence, committed);
    }

    private void Current(MediaAcceptanceAuthority currentAuthority, DateTimeOffset now,
        MediaDmsEvidence currentEvidence, MediaCommittedLink? currentCommitted)
    {
        MediaAcceptance.CheckReadyReadback(reservation, currentAuthority, now, currentEvidence, currentCommitted);
        // A valid but different grant, revision or expiry also requires a
        // fresh work item rather than silently reusing earlier readback.
        if (currentAuthority != authority || now < observedAt) throw Forbidden();
        if (currentEvidence != evidence || currentCommitted != committed) throw Conflict();
    }

    // Only the canonical reserved object address and bounded original size.
    // The adapter must supply a fresh scoped observation immediately before
    // starting I/O; no lock is implied by these pure evidence records. On
    // completion there is still no permission to return bytes or a receipt.
    internal async Task<MediaLinkReadback> Read(IDocumentObjects objects, MediaAcceptanceAuthority currentAuthority,
        DateTimeOffset now, MediaDmsEvidence currentEvidence, MediaCommittedLink? currentCommitted,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ct.ThrowIfCancellationRequested();
        if (stored is not null) throw Conflict();
        Current(currentAuthority, now, currentEvidence, currentCommitted);
        byte[] bytes;
        try
        {
            bytes = await objects.Get(reservation.Address, reservation.Capture.Original.Size, ct);
        }
        catch (IOException) when (!ct.IsCancellationRequested)
        {
            throw Unavailable();
        }
        ct.ThrowIfCancellationRequested();
        // Reject out-of-bound or truncated adapter response BEFORE making a
        // copy. Detach even if the adapter later mutates its returned array.
        if (bytes is null || bytes.Length != reservation.Capture.Original.Size ||
            bytes.Length > MediaTransfer.MaximumSize) throw Unavailable();
        var copy = bytes.ToArray();
        if (!MediaAcceptance.ExactBytes(reservation.Capture.Original, copy)) throw Unavailable();
        ct.ThrowIfCancellationRequested();
        return new(reservation, authority, now, evidence, committed, new(reservation.Address, copy));
    }

    // A verified readback can only prepare a link; it cannot confirm that any
    // link was written. Actual link persistence must be atomic with the
    // future authorized current DMS/assignment check.
    internal MediaLinkProposal Propose(MediaAcceptanceAuthority currentAuthority, DateTimeOffset now,
        MediaDmsEvidence currentEvidence, CancellationToken ct)
    {
        if (authority.Action != MediaAcceptanceAction.Link || stored is null ||
            Interlocked.Exchange(ref consumed, 1) != 0) throw Conflict();
        ct.ThrowIfCancellationRequested();
        Current(currentAuthority, now, currentEvidence, null);
        var proposal = MediaAcceptance.ProposeReadyReadback(reservation, currentAuthority, now, currentEvidence, stored);
        ct.ThrowIfCancellationRequested();
        return proposal;
    }

    // Recover only the exact existing committed row, not a new receipt or
    // a generic ready file. A lost response requires another authorized
    // exact readback; the verified work can finish at most once in this
    // process (even if final authority fails), never as reusable permission.
    internal MediaLinkReceipt Replay(MediaAcceptanceAuthority currentAuthority, DateTimeOffset now,
        MediaDmsEvidence currentEvidence, MediaCommittedLink currentCommitted, CancellationToken ct)
    {
        if (authority.Action != MediaAcceptanceAction.Replay || stored is null || committed is null ||
            Interlocked.Exchange(ref consumed, 1) != 0) throw Conflict();
        ct.ThrowIfCancellationRequested();
        Current(currentAuthority, now, currentEvidence, currentCommitted);
        var receipt = MediaAcceptance.RecoverCommitted(reservation, currentAuthority, now, currentEvidence, stored, currentCommitted);
        ct.ThrowIfCancellationRequested();
        return receipt;
    }
}
