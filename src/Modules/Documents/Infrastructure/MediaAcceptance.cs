using CraftOS.Documents.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Documents;

// The future mobile contract must retain its actual capture revision. Never
// assign a new revision to an old spool row whose capture evidence is unknown.
internal sealed record MediaCapture(MediaOriginal Original, Guid DeviceId, long CaptureRevision)
{
    internal bool Valid => DeviceId != Guid.Empty && CaptureRevision > 0 &&
        Original is { Order.Valid: true, Revision: > 0, Format: "png", Size: >= 45 and <= MediaTransfer.MaximumSize,
            Digest.Length: 64 } && Original.MediaId != Guid.Empty && Original.Digest.All(char.IsAsciiHexDigitLower);
}

// IDs are reserved by the future durable receiving transaction, not chosen
// by the uploader. The exact original may never adopt another DMS reservation.
internal sealed record MediaReservation(MediaCapture Capture, Guid DocumentId, Guid VersionId, Guid LinkId)
{
    internal StorageAddress Address => new(Capture.Original.Order.TenantId, DocumentId, VersionId);
    // Canonical existing DocumentObjects key, not caller metadata. A persisted link must pin it.
    internal string ObjectPath => $"library/{Address.TenantId:D}/{Address.DocumentId:D}/{Address.VersionId:D}";

    internal bool Valid => Capture is { Valid: true } && DocumentId != Guid.Empty && VersionId != Guid.Empty &&
        LinkId != Guid.Empty && DocumentId != VersionId && LinkId != DocumentId && LinkId != VersionId;
}

internal enum MediaAcceptanceAction { Receive, Review, Link, Replay }

// Internal, trusted, freshly scoped per action. The eventual adapter must
// hold the existing assignment/workplace/Identity locks and current DMS
// rights while invoking it. These values are never a public authorization or
// a stored bearer, and cannot authorize a different reservation or action.
internal sealed record MediaAcceptanceAuthority(MediaReservation Reservation, MediaAcceptanceAction Action,
    long CurrentGrantRevision, bool Active, bool MayReadDocuments, bool MayWriteDocuments, DateTimeOffset ExpiresAt);

internal enum MediaAcceptanceStage { Received, AwaitingReview, Rejected, ReadyForLink, Linked }

// Snapshot of the actual DMS-owned rows; transport success alone or a public
// FileEntry marked ready is not adequate evidence. No evidence is persisted
// by this pure core; the future authoritative DMS read must obtain these rows.
internal sealed record MediaDmsEvidence(DocumentRecord Record, StoredVersion Version, Quarantine Quarantine, FileIndex? Index);
internal sealed record MediaStoredObject(StorageAddress Address, ReadOnlyMemory<byte> Content);
internal sealed record MediaDocumentVersion(Guid DocumentId, Guid VersionId, long Version, string Digest, string ObjectPath);
internal sealed record MediaLinkProposal(MediaReservation Reservation, MediaDocumentVersion Version);

// Evidence of the actual future persisted explicit order link. Only the
// trusted committed-row adapter may supply it, not the mobile caller or a
// scan result. This draft does not create that transaction or its table.
internal sealed record MediaCommittedLink(MediaReservation Reservation, MediaDocumentVersion Version, DateTimeOffset CommittedAt);
internal sealed record MediaLinkReceipt(MediaReservation Reservation, MediaDocumentVersion Version, DateTimeOffset CommittedAt);

internal sealed class MediaAcceptance
{
    internal MediaReservation Reservation { get; }
    internal MediaAcceptanceStage Stage { get; }
    private readonly MediaLinkReceipt? receipt;

    private MediaAcceptance(MediaReservation reservation, MediaAcceptanceStage stage, MediaLinkReceipt? receipt = null)
    {
        Reservation = reservation;
        Stage = stage;
        this.receipt = receipt;
    }

    internal static MediaAcceptance Reserve(MediaReservation reservation, MediaAcceptanceAuthority authority,
        DateTimeOffset now, MediaTransfer transfer, Stream staging)
    {
        Check(reservation, authority, MediaAcceptanceAction.Receive, now);
        VerifyTransport(reservation, authority, now, transfer, staging);
        return new(reservation, MediaAcceptanceStage.Received);
    }

    // Recovery of a lost transport response requires the same verified bytes,
    // not a detached 'received' flag. Terminal states do not return a
    // transport acknowledgement; a final link needs its explicit replay.
    internal MediaCapture ConfirmBytes(MediaAcceptanceAuthority authority, DateTimeOffset now,
        MediaTransfer transfer, Stream staging)
    {
        Check(Reservation, authority, MediaAcceptanceAction.Receive, now);
        if (Stage is MediaAcceptanceStage.Rejected or MediaAcceptanceStage.Linked) throw Conflict();
        VerifyTransport(Reservation, authority, now, transfer, staging);
        return Reservation.Capture;
    }

    internal MediaAcceptance ObserveDms(MediaAcceptanceAuthority authority, DateTimeOffset now,
        MediaDmsEvidence evidence, MediaStoredObject? stored = null)
    {
        Check(Reservation, authority, MediaAcceptanceAction.Review, now);
        if (Stage == MediaAcceptanceStage.Linked) throw Conflict();
        var observed = DmsState(evidence, stored, now, historical: false);
        // A terminal rejection cannot be converted into a release; nor may a
        // previously ready original regress or switch to another DMS version.
        if (Stage is MediaAcceptanceStage.Rejected or MediaAcceptanceStage.ReadyForLink)
        {
            if (observed != Stage) throw Conflict();
            return this;
        }
        return new(Reservation, observed);
    }

    internal MediaLinkProposal ProposeLink(MediaAcceptanceAuthority authority, DateTimeOffset now,
        MediaDmsEvidence evidence, MediaStoredObject stored)
    {
        Check(Reservation, authority, MediaAcceptanceAction.Link, now);
        if (Stage != MediaAcceptanceStage.ReadyForLink || DmsState(evidence, stored, now, historical: false) != Stage)
            throw Conflict();
        return new(Reservation, Version(evidence.Version));
    }

    // The adapter must supply the actual committed link under a fresh exact
    // authority; a proposal or a ready DMS row cannot produce this receipt.
    internal (MediaAcceptance Acceptance, MediaLinkReceipt Receipt) ConfirmCommittedLink(MediaAcceptanceAuthority authority,
        DateTimeOffset now, MediaDmsEvidence evidence, MediaStoredObject stored, MediaCommittedLink committed)
    {
        var proposal = ProposeLink(authority, now, evidence, stored);
        CheckCommitted(proposal, committed, evidence.Index!.ReleasedAt, now);
        var result = new MediaLinkReceipt(Reservation, proposal.Version, committed.CommittedAt);
        return (new(Reservation, MediaAcceptanceStage.Linked, result), result);
    }

    internal MediaLinkReceipt ReplayLink(MediaAcceptanceAuthority authority, DateTimeOffset now,
        MediaDmsEvidence evidence, MediaStoredObject stored, MediaCommittedLink committed)
    {
        Check(Reservation, authority, MediaAcceptanceAction.Replay, now);
        if (Stage != MediaAcceptanceStage.Linked || receipt is null ||
            DmsState(evidence, stored, now, historical: true) != MediaAcceptanceStage.ReadyForLink) throw Conflict();
        var proposal = new MediaLinkProposal(Reservation, Version(evidence.Version));
        CheckCommitted(proposal, committed, evidence.Index!.ReleasedAt, now);
        // The released original is explicit. A later DMS document revision or
        // successor does not replace the historically linked file version.
        if (receipt.Reservation != committed.Reservation || receipt.Version != committed.Version ||
            receipt.CommittedAt != committed.CommittedAt) throw Conflict();
        return receipt;
    }

    // Recovery after process/response loss is driven by the committed row,
    // not by reconstructing a link from a ready file or from client metadata.
    // The future adapter must read its exact persisted reservation and link
    // under the same current authority. No persistence is implemented here.
    internal static MediaLinkReceipt RecoverCommitted(MediaReservation reservation, MediaAcceptanceAuthority authority,
        DateTimeOffset now, MediaDmsEvidence evidence, MediaStoredObject stored, MediaCommittedLink committed)
    {
        Check(reservation, authority, MediaAcceptanceAction.Replay, now);
        var reader = new MediaAcceptance(reservation, MediaAcceptanceStage.Linked);
        if (reader.DmsState(evidence, stored, now, historical: true) != MediaAcceptanceStage.ReadyForLink) throw Conflict();
        var proposal = new MediaLinkProposal(reservation, reader.Version(evidence.Version));
        CheckCommitted(proposal, committed, evidence.Index!.ReleasedAt, now);
        return new(reservation, proposal.Version, committed.CommittedAt);
    }

    private static void Check(MediaReservation reservation, MediaAcceptanceAuthority authority,
        MediaAcceptanceAction action, DateTimeOffset now)
    {
        if (authority is not { Active: true, MayReadDocuments: true, MayWriteDocuments: true } ||
            authority.Reservation != reservation || authority.Action != action || now >= authority.ExpiresAt)
            throw Forbidden();
        if (reservation is not { Valid: true }) throw Invalid();
        if (authority.CurrentGrantRevision < reservation.Capture.CaptureRevision) throw Forbidden();
    }

    private static void VerifyTransport(MediaReservation reservation, MediaAcceptanceAuthority authority,
        DateTimeOffset now, MediaTransfer transfer, Stream staging)
    {
        if (transfer.Original != reservation.Capture.Original ||
            !transfer.Verify(new(reservation.Capture.Original, true, authority.ExpiresAt), now, staging)) throw Conflict();
    }

    private MediaDocumentVersion Version(StoredVersion file) => new(file.DocumentId, file.Id, file.Version, file.Digest, Reservation.ObjectPath);

    private static void CheckCommitted(MediaLinkProposal proposal, MediaCommittedLink committed, DateTime releasedAt, DateTimeOffset now)
    {
        if (committed is null || proposal.Reservation != committed.Reservation || proposal.Version != committed.Version ||
            committed.CommittedAt == default || committed.CommittedAt.Offset != TimeSpan.Zero || committed.CommittedAt > now || committed.CommittedAt.UtcDateTime < releasedAt)
            throw Conflict();
    }

    // Before any object I/O, check only the exact persisted ready metadata
    // and (for replay) the actual immutable committed receipt. This method
    // deliberately returns no state/receipt and cannot establish readiness.
    internal static void CheckReadyReadback(MediaReservation reservation, MediaAcceptanceAuthority authority,
        DateTimeOffset now, MediaDmsEvidence evidence, MediaCommittedLink? committed)
    {
        if (authority is not { Action: MediaAcceptanceAction.Link or MediaAcceptanceAction.Replay } ||
            now == default || now.Offset != TimeSpan.Zero || authority.ExpiresAt.Offset != TimeSpan.Zero)
            throw Forbidden();
        Check(reservation, authority, authority.Action, now);
        var reader = new MediaAcceptance(reservation, MediaAcceptanceStage.Received);
        if (evidence is not { Version.State: "ready" } ||
            reader.DmsMetadataState(evidence, now, historical: authority.Action == MediaAcceptanceAction.Replay) !=
            MediaAcceptanceStage.ReadyForLink) throw Conflict();
        if (authority.Action == MediaAcceptanceAction.Replay)
        {
            if (committed is null) throw Conflict();
            CheckCommitted(new(reservation, reader.Version(evidence.Version)), committed, evidence.Index!.ReleasedAt, now);
        }
        else if (committed is not null) throw Conflict();
    }

    // A verified readback of an existing ready row can prepare a proposal,
    // never a persisted link or receipt. The same full exact bytes/state
    // validator used by ProposeLink is still mandatory.
    internal static MediaLinkProposal ProposeReadyReadback(MediaReservation reservation, MediaAcceptanceAuthority authority,
        DateTimeOffset now, MediaDmsEvidence evidence, MediaStoredObject stored)
    {
        CheckReadyReadback(reservation, authority, now, evidence, null);
        return new MediaAcceptance(reservation, MediaAcceptanceStage.ReadyForLink).ProposeLink(authority, now, evidence, stored);
    }

    private MediaAcceptanceStage DmsState(MediaDmsEvidence evidence, MediaStoredObject? stored, DateTimeOffset now, bool historical)
    {
        var stage = DmsMetadataState(evidence, now, historical);
        if (stage == MediaAcceptanceStage.ReadyForLink)
        {
            if (stored is null || stored.Address != Reservation.Address ||
                !ExactBytes(Reservation.Capture.Original, stored.Content)) throw Conflict();
        }
        else if (stored is not null) throw Conflict();
        return stage;
    }

    // Private metadata predicate, never used to return a publicly readable
    // state. Object content must be independently read and checked afterwards.
    private MediaAcceptanceStage DmsMetadataState(MediaDmsEvidence evidence, DateTimeOffset now, bool historical)
    {
        if (evidence is not { Record: not null, Version: not null, Quarantine: not null }) throw Conflict();
        var original = Reservation.Capture.Original;
        var order = original.Order;
        var (record, version, quarantine, index) = evidence;
        // DMS links do not contain OrderId; they cannot establish order
        // authority. The reservation plus exact current authority do that.
        // Require only the personal uploaded original and its exact property
        // and project, not a team-shared or arbitrary equipment document.
        if (record.TenantId != order.TenantId || record.Id != Reservation.DocumentId ||
            record.CustomerId != order.CustomerId || record.ProjectId != order.ProjectId || record.PropertyId != order.SiteId ||
            record.EquipmentId is not null || record.Team || record.ActorId != order.UserId ||
            record.OwnerMembershipId != order.MembershipId || record.Revision < 1 || record.CreatedAt.Kind != DateTimeKind.Utc || record.CreatedAt > version.CreatedAt ||
            version.CreatedAt.Kind != DateTimeKind.Utc || version.CreatedAt > now.UtcDateTime ||
            (!historical && (record.Revision != 1 || record.Incoming || record.Category is not null || record.DocumentDate is not null ||
                record.ResponsibleId is not null || record.DueOn is not null || record.CompletedAt is not null)) ||
            version.TenantId != order.TenantId || version.DocumentId != record.Id || version.Id != Reservation.VersionId ||
            version.Version != 1 || version.ParentId is not null || version.Reason is not null || version.ActorId != order.UserId ||
            version.Format != original.Format || version.Size != original.Size || version.Digest != original.Digest ||
            quarantine.TenantId != order.TenantId || quarantine.VersionId != version.Id)
            throw Conflict();

        switch (version.State)
        {
            case "pending":
            case "unavailable":
                if (historical || version.CheckedAt is not null || index is not null ||
                    quarantine.Content is not byte[] pending || !ExactBytes(original, pending)) throw Conflict();
                return MediaAcceptanceStage.AwaitingReview;
            case "rejected":
                if (historical || version.CheckedAt is not DateTime rejectedAt || rejectedAt.Kind != DateTimeKind.Utc ||
                    rejectedAt < version.CreatedAt || rejectedAt > now.UtcDateTime ||
                    index is not null || quarantine.Content is not null) throw Conflict();
                return MediaAcceptanceStage.Rejected;
            case "ready":
                // The ready row is meaningful only with its exact released
                // index, cleared quarantine, and actual verified object bytes.
                if (version.CheckedAt is not DateTime checkedAt || checkedAt.Kind != DateTimeKind.Utc || checkedAt < version.CreatedAt ||
                    index is null || index.TenantId != order.TenantId || index.VersionId != version.Id ||
                    index.ReleasedAt.Kind != DateTimeKind.Utc || index.ReleasedAt < checkedAt || index.ReleasedAt > now.UtcDateTime || quarantine.Content is not null) throw Conflict();
                return MediaAcceptanceStage.ReadyForLink;
            default:
                throw Conflict();
        }
    }

    internal static bool ExactBytes(MediaOriginal original, ReadOnlyMemory<byte> source)
    {
        if (source.Length != original.Size || source.Length > MediaTransfer.MaximumSize) return false;
        var bytes = source.ToArray();
        return UploadRules.Hash(bytes) == original.Digest && UploadRules.Matches(original.Format, bytes);
    }
}
