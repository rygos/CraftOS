using CraftOS.Context;
using CraftOS.Documents.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Documents;

// Private work prepared from an authorized, persisted reservation and its
// exact DMS-owned pending/unavailable rows. A future adapter must commit
// this snapshot before doing scanner/object I/O outside authority locks;
// neither the work item nor its outcome is a current permission or receipt.
internal sealed class MediaDocumentReview
{
    internal MediaReservation Reservation { get; }
    private readonly byte[] original;

    private MediaDocumentReview(MediaReservation reservation, byte[] original)
    {
        Reservation = reservation;
        this.original = original;
    }

    internal static MediaDocumentReview Prepare(MediaAcceptance acceptance, MediaAcceptanceAuthority authority,
        DateTimeOffset now, MediaDmsEvidence pending)
    {
        ArgumentNullException.ThrowIfNull(acceptance);
        // ObserveDms checks the exact tenant/owner/order/document/version,
        // quarantine bytes and current review authority before any scan I/O.
        var observed = acceptance.ObserveDms(authority, now, pending);
        if (observed.Stage != MediaAcceptanceStage.AwaitingReview ||
            pending.Quarantine.Content is not byte[] bytes) throw Conflict();
        var copy = bytes.ToArray();
        // Defensive copy: the caller owns the original byte array.
        if (!SameBytes(acceptance.Reservation, copy)) throw Conflict();
        return new(acceptance.Reservation, copy);
    }

    internal sealed class Outcome
    {
        internal MediaReservation Reservation { get; }
        internal ScanOutcome State { get; }
        internal MediaStoredObject? Stored { get; }

        internal Outcome(MediaReservation reservation, ScanOutcome state, MediaStoredObject? stored)
        {
            Reservation = reservation;
            State = state;
            Stored = stored;
        }
    }

    // Existing DMS scanner and object-storage ports only; no external
    // endpoint or caller-supplied path. Idempotent retries use the exact
    // reserved object name and exact immutable original. Deadlines/cancel
    // remain the existing adapter's responsibility. The returned outcome
    // must be checked against the persisted state under fresh authority
    // before recording scan release, terminal rejection or any link.
    internal async Task<Outcome> Inspect(IUploadScanner scanner, IDocumentObjects objects, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var scanInput = original.ToArray();
        var verdict = await scanner.Check(scanInput, ct);
        ct.ThrowIfCancellationRequested();
        if (!scanInput.AsSpan().SequenceEqual(original)) throw Conflict();
        if (verdict is ScanOutcome.Rejected or ScanOutcome.Unavailable)
            return new(Reservation, verdict, null);
        if (verdict != ScanOutcome.Clean) throw Conflict();

        var address = new StorageAddress(Reservation.Capture.Original.Order.TenantId,
            Reservation.DocumentId, Reservation.VersionId);
        try
        {
            var objectInput = original.ToArray();
            await objects.Put(address, objectInput, ct);
            ct.ThrowIfCancellationRequested();
            if (!objectInput.AsSpan().SequenceEqual(original)) throw Conflict();
            var stored = await objects.Get(address, original.Length, ct);
            ct.ThrowIfCancellationRequested();
            if (stored is null) throw Unavailable();
            var copy = stored.ToArray();
            if (!SameBytes(Reservation, copy)) throw Unavailable();
            return new(Reservation, ScanOutcome.Clean, new(address, copy));
        }
        catch (ModuleException e) when (e.Failure == Failure.Unavailable && !ct.IsCancellationRequested)
        {
            return new(Reservation, ScanOutcome.Unavailable, null);
        }
    }

    private static bool SameBytes(MediaReservation reservation, byte[] bytes)
    {
        var source = reservation.Capture.Original;
        return bytes.Length == source.Size && bytes.Length <= MediaTransfer.MaximumSize &&
            UploadRules.Hash(bytes) == source.Digest && UploadRules.Matches(source.Format, bytes);
    }
}
