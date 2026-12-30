using System.Text.Json;
using CraftOS.Context;
using CraftOS.Documents;
using CraftOS.Documents.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class MediaAcceptanceTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);

    // Synthetic valid PNG with the existing transport test's bounded tEXt
    // padding. Real files are used only inside this disposable test directory.
    private static byte[] Png() =>
        [.. Convert.FromHexString("89504e470d0a1a0a0000000d49484452000000010000000108000000003a7e9b55"),
         .. Convert.FromHexString("00020000744558744e6f746500"), .. Enumerable.Repeat((byte)'a', 131072 - 5),
         .. Convert.FromHexString("939f202a0000000a49444154789c63a8070000810080d394534a0000000049454e44ae426082")];

    private sealed class Fixture : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("craftos-media-accept-");
        internal readonly byte[] Bytes = Png();
        internal readonly MediaReservation Binding;
        internal readonly FileStream Staging;
        internal readonly MediaPermit TransferPermit;
        internal MediaTransfer Transfer { get; private set; }
        internal DocumentRecord Record { get; }
        internal StoredVersion Pending { get; }
        internal Quarantine Quarantine { get; }
        internal MediaStoredObject Stored { get; }

        internal Fixture(bool complete = true)
        {
            var order = new MediaOrder(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), 2, Guid.NewGuid(), 3, null, Guid.NewGuid(), 4, Guid.NewGuid(), Guid.NewGuid(), 5,
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var original = new MediaOriginal(order, Guid.NewGuid(), 1, "png", Bytes.Length, UploadRules.Hash(Bytes));
            Binding = new(new(original, Guid.NewGuid(), 2), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            TransferPermit = new(original, true, Now.AddHours(1));
            File.WriteAllBytes(Path.Combine(directory.FullName, "original.png"), Bytes);
            Staging = File.Open(Path.Combine(directory.FullName, "staging.png"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            Transfer = MediaTransfer.Start(original, TransferPermit, Now, Staging);
            Record = new(order.TenantId, Binding.DocumentId, order.CustomerId, order.SiteId, order.ProjectId, null,
                order.UserId, order.MembershipId, false, "Synthetische Aufnahme", Now.UtcDateTime, 1,
                null, null, null, null, null);
            Pending = new(order.TenantId, Binding.VersionId, Binding.DocumentId, 1, "aufnahme.png", "png", Bytes.Length,
                original.Digest, "pending", null, order.UserId, Now.UtcDateTime);
            Quarantine = new(order.TenantId, Binding.VersionId, Bytes.ToArray());
            Stored = new(new(order.TenantId, Binding.DocumentId, Binding.VersionId), Bytes.ToArray());
            SendBlock();
            if (complete) Finish();
        }

        internal MediaAcceptanceAuthority Permit(MediaAcceptanceAction action, long currentRevision = 3) =>
            new(Binding, action, currentRevision, true, true, true, Now.AddMinutes(10));
        internal MediaDmsEvidence Waiting => new(Record, Pending, Quarantine, null);
        internal MediaDmsEvidence Ready => new(Record, Pending with { State = "ready", CheckedAt = Now.UtcDateTime },
            Quarantine with { Content = null }, new(Record.TenantId, Pending.Id, Record.Title, Now.UtcDateTime));
        internal MediaAcceptance Received => MediaAcceptance.Reserve(Binding, Permit(MediaAcceptanceAction.Receive), Now, Transfer, Staging);
        internal MediaAcceptance ReadyToLink => Received.ObserveDms(Permit(MediaAcceptanceAction.Review), Now, Ready, Stored);
        internal void SendBlock()
        {
            var offset = Transfer.Offset;
            var block = Bytes.AsSpan(offset, Math.Min(MediaTransfer.BlockSize, Bytes.Length - offset)).ToArray();
            Transfer = Transfer.Receive(TransferPermit, Now, Staging, new(Binding.Capture.Original, offset, block, UploadRules.Hash(block)));
        }
        internal void Finish() { while (Transfer.Offset < Bytes.Length) SendBlock(); }
        internal void OriginalUnchanged() => Assert.Equal(Bytes, File.ReadAllBytes(Path.Combine(directory.FullName, "original.png")));
        internal MediaCommittedLink Persisted(MediaLinkProposal proposal) => new(proposal.Reservation, proposal.Version, Now);

        public void Dispose() { Staging.Dispose(); directory.Delete(true); }
    }

    private static void Fails(Failure reason, Action operation) => Assert.Equal(reason, Assert.Throws<ModuleException>(operation).Failure);

    [Fact]
    public void ActualCompleteTransportIsRequiredAndNeverAReleaseOrLink()
    {
        using var f = new Fixture(complete: false);
        Fails(Failure.Conflict, () => { _ = f.Received; });
        f.Finish();
        var accepted = f.Received;
        Assert.Equal(MediaAcceptanceStage.Received, accepted.Stage);
        Assert.Equal(f.Binding.Capture, accepted.ConfirmBytes(f.Permit(MediaAcceptanceAction.Receive), Now, f.Transfer, f.Staging));
        Fails(Failure.Conflict, () => accepted.ProposeLink(f.Permit(MediaAcceptanceAction.Link), Now, f.Ready, f.Stored));
        f.Staging.Position = 40;
        f.Staging.WriteByte((byte)(f.Bytes[40] ^ 1)); f.Staging.Flush(true);
        Fails(Failure.Conflict, () => accepted.ConfirmBytes(f.Permit(MediaAcceptanceAction.Receive), Now, f.Transfer, f.Staging));
        f.OriginalUnchanged();
    }

    [Fact]
    public void PendingUnavailableAndRejectedKeepOriginalAndCannotCreateLink()
    {
        using var f = new Fixture();
        var wait = f.Received.ObserveDms(f.Permit(MediaAcceptanceAction.Review), Now, f.Waiting);
        Assert.Equal(MediaAcceptanceStage.AwaitingReview, wait.Stage);
        wait = wait.ObserveDms(f.Permit(MediaAcceptanceAction.Review), Now, f.Waiting with { Version = f.Pending with { State = "unavailable" } });
        Assert.Equal(MediaAcceptanceStage.AwaitingReview, wait.Stage);
        Fails(Failure.Conflict, () => wait.ProposeLink(f.Permit(MediaAcceptanceAction.Link), Now, f.Ready, f.Stored));
        var rejected = f.Waiting with { Version = f.Pending with { State = "rejected", CheckedAt = Now.UtcDateTime },
            Quarantine = f.Quarantine with { Content = null } };
        var closed = wait.ObserveDms(f.Permit(MediaAcceptanceAction.Review), Now, rejected);
        Assert.Equal(MediaAcceptanceStage.Rejected, closed.Stage);
        Assert.Same(closed, closed.ObserveDms(f.Permit(MediaAcceptanceAction.Review), Now, rejected));
        Fails(Failure.Conflict, () => closed.ObserveDms(f.Permit(MediaAcceptanceAction.Review), Now, f.Ready, f.Stored));
        Fails(Failure.Conflict, () => closed.ConfirmBytes(f.Permit(MediaAcceptanceAction.Receive), Now, f.Transfer, f.Staging));
        Assert.Equal(f.Bytes.Length, f.Staging.Length);
        f.OriginalUnchanged();
    }

    [Fact]
    public void GenericDmsReadyAndWrongDocumentOrObjectNeverEstablishAttachment()
    {
        using var f = new Fixture();
        var ready = f.Ready;
        var bad = new MediaDmsEvidence[]
        {
            ready with { Record = f.Record with { Id = Guid.NewGuid() } },
            ready with { Record = f.Record with { TenantId = Guid.NewGuid() } },
            ready with { Record = f.Record with { ActorId = Guid.NewGuid() } },
            ready with { Record = f.Record with { OwnerMembershipId = Guid.NewGuid() } },
            ready with { Record = f.Record with { CustomerId = Guid.NewGuid() } },
            ready with { Record = f.Record with { ProjectId = Guid.NewGuid() } },
            ready with { Record = f.Record with { PropertyId = Guid.NewGuid() } },
            ready with { Record = f.Record with { Team = true } },
            ready with { Record = f.Record with { EquipmentId = Guid.NewGuid() } },
            ready with { Record = f.Record with { Revision = 2 } },
            ready with { Record = f.Record with { Incoming = true } },
            ready with { Version = ready.Version with { Id = Guid.NewGuid() } },
            ready with { Version = ready.Version with { ActorId = Guid.NewGuid() } },
            ready with { Version = ready.Version with { DocumentId = Guid.NewGuid() } },
            ready with { Version = ready.Version with { Version = 2, ParentId = Guid.NewGuid() } },
            ready with { Version = ready.Version with { Digest = new string('0', 64) } },
            ready with { Version = ready.Version with { Size = f.Bytes.Length + 1 } },
            ready with { Version = ready.Version with { Format = "pdf" } },
            ready with { Version = ready.Version with { CheckedAt = null } },
            ready with { Index = null },
            ready with { Index = ready.Index! with { VersionId = Guid.NewGuid() } },
            ready with { Index = ready.Index! with { ReleasedAt = Now.AddTicks(-1).UtcDateTime } },
            ready with { Index = ready.Index! with { ReleasedAt = Now.AddTicks(1).UtcDateTime } },
            ready with { Version = ready.Version with { CreatedAt = Now.AddTicks(1).UtcDateTime } },
            ready with { Quarantine = f.Quarantine },
            ready with { Quarantine = ready.Quarantine with { VersionId = Guid.NewGuid() } },
            f.Waiting with { Quarantine = f.Quarantine with { Content = new byte[f.Bytes.Length] } }
        };
        var accepted = f.Received;
        foreach (var evidence in bad)
            Fails(Failure.Conflict, () => accepted.ObserveDms(f.Permit(MediaAcceptanceAction.Review), Now, evidence,
                evidence.Version.State == "ready" ? f.Stored : null));
        Fails(Failure.Conflict, () => accepted.ObserveDms(f.Permit(MediaAcceptanceAction.Review), Now, ready));
        Fails(Failure.Conflict, () => accepted.ObserveDms(f.Permit(MediaAcceptanceAction.Review), Now, ready,
            f.Stored with { Address = f.Stored.Address with { DocumentId = Guid.NewGuid() } }));
        var corrupt = f.Bytes.ToArray(); corrupt[^20] ^= 1;
        Fails(Failure.Conflict, () => accepted.ObserveDms(f.Permit(MediaAcceptanceAction.Review), Now, ready,
            f.Stored with { Content = corrupt }));
        Assert.Equal(MediaAcceptanceStage.Received, accepted.Stage);
    }

    [Fact]
    public void ExplicitCommittedLinkAndHistoricalReplayRemainImmutableAfterRecovery()
    {
        using var f = new Fixture();
        var ready = f.ReadyToLink;
        Assert.Equal(MediaAcceptanceStage.ReadyForLink, ready.Stage);
        var proposal = ready.ProposeLink(f.Permit(MediaAcceptanceAction.Link), Now, f.Ready, f.Stored);
        var committed = f.Persisted(proposal);
        Fails(Failure.Conflict, () => ready.ReplayLink(f.Permit(MediaAcceptanceAction.Replay), Now, f.Ready, f.Stored, committed));
        Fails(Failure.Conflict, () => ready.ConfirmCommittedLink(f.Permit(MediaAcceptanceAction.Link), Now, f.Ready, f.Stored,
            committed with { Reservation = f.Binding with { LinkId = Guid.NewGuid() } }));
        Fails(Failure.Conflict, () => ready.ConfirmCommittedLink(f.Permit(MediaAcceptanceAction.Link), Now, f.Ready, f.Stored,
            committed with { Version = proposal.Version with { VersionId = Guid.NewGuid() } }));
        Fails(Failure.Conflict, () => ready.ConfirmCommittedLink(f.Permit(MediaAcceptanceAction.Link), Now, f.Ready, f.Stored,
            committed with { CommittedAt = Now.AddTicks(1) }));
        Fails(Failure.Conflict, () => ready.ConfirmCommittedLink(f.Permit(MediaAcceptanceAction.Link), Now, f.Ready, f.Stored,
            committed with { CommittedAt = Now.AddTicks(-1) }));
        // A valid byte hash and the same IDs cannot substitute another stored object path.
        var wrongPath = committed with { Version = proposal.Version with { ObjectPath = f.Binding.ObjectPath + "/other" } };
        Fails(Failure.Conflict, () => ready.ConfirmCommittedLink(f.Permit(MediaAcceptanceAction.Link), Now, f.Ready, f.Stored, wrongPath));
        var wrongStored = f.Stored with { Address = f.Stored.Address with { VersionId = Guid.NewGuid() } };
        Fails(Failure.Conflict, () => ready.ProposeLink(f.Permit(MediaAcceptanceAction.Link), Now, f.Ready, wrongStored));
        var result = ready.ConfirmCommittedLink(f.Permit(MediaAcceptanceAction.Link), Now, f.Ready, f.Stored, committed);
        Assert.Equal(MediaAcceptanceStage.Linked, result.Acceptance.Stage);
        Assert.Equal(f.Binding, result.Receipt.Reservation);
        Assert.Equal(new MediaDocumentVersion(f.Binding.DocumentId, f.Binding.VersionId, 1, f.Binding.Capture.Original.Digest, f.Binding.ObjectPath), result.Receipt.Version);
        // A later document revision, including a pending successor, does not
        // replace the explicitly released original version in this receipt.
        var historical = f.Ready with { Record = f.Record with { Revision = 2, Incoming = true } };
        Assert.Equal(result.Receipt, result.Acceptance.ReplayLink(f.Permit(MediaAcceptanceAction.Replay, 4), Now.AddMinutes(1), historical, f.Stored, committed));
        // Recreate only the typed committed-row evidence after response/process
        // loss; this serialisation is a test of the contract, not production persistence.
        var restored = JsonSerializer.Deserialize<MediaCommittedLink>(JsonSerializer.Serialize(committed))!;
        Assert.Equal(result.Receipt, MediaAcceptance.RecoverCommitted(f.Binding, f.Permit(MediaAcceptanceAction.Replay, 4),
            Now.AddMinutes(1), historical, f.Stored, restored));
        Fails(Failure.Conflict, () => result.Acceptance.ReplayLink(f.Permit(MediaAcceptanceAction.Replay), Now,
            historical with { Version = historical.Version with { Id = Guid.NewGuid(), Version = 2 } }, f.Stored, restored));
        Fails(Failure.Conflict, () => result.Acceptance.ReplayLink(f.Permit(MediaAcceptanceAction.Replay), Now, historical, f.Stored, wrongPath));
        Fails(Failure.Conflict, () => MediaAcceptance.RecoverCommitted(f.Binding, f.Permit(MediaAcceptanceAction.Replay), Now, historical, f.Stored, wrongPath));
        Fails(Failure.Conflict, () => MediaAcceptance.RecoverCommitted(f.Binding, f.Permit(MediaAcceptanceAction.Replay), Now, historical, wrongStored, restored));
        Fails(Failure.Conflict, () => result.Acceptance.ConfirmBytes(f.Permit(MediaAcceptanceAction.Receive), Now, f.Transfer, f.Staging));
        Assert.DoesNotContain(Convert.ToBase64String(f.Bytes), JsonSerializer.Serialize(result.Receipt), StringComparison.Ordinal);
        f.OriginalUnchanged();
    }

    [Fact]
    public void AuthorityIsFreshAndBindsActionDeviceCaptureAssignmentAndReservedTarget()
    {
        using var f = new Fixture();
        var ready = f.ReadyToLink;
        var good = f.Permit(MediaAcceptanceAction.Link);
        var binding = f.Binding;
        var capture = binding.Capture;
        var original = capture.Original;
        var wrong = new[]
        {
            good with { Active = false }, good with { MayReadDocuments = false }, good with { MayWriteDocuments = false },
            good with { ExpiresAt = Now }, good with { CurrentGrantRevision = 1 }, good with { Action = MediaAcceptanceAction.Receive },
            good with { Reservation = binding with { DocumentId = Guid.NewGuid() } },
            good with { Reservation = binding with { VersionId = Guid.NewGuid() } },
            good with { Reservation = binding with { LinkId = Guid.NewGuid() } },
            good with { Reservation = binding with { Capture = capture with { DeviceId = Guid.NewGuid() } } },
            good with { Reservation = binding with { Capture = capture with { CaptureRevision = 1 } } },
            good with { Reservation = binding with { Capture = capture with { Original = original with { MediaId = Guid.NewGuid() } } } },
            good with { Reservation = binding with { Capture = capture with { Original = original with { Digest = new string('0', 64) } } } },
            good with { Reservation = binding with { Capture = capture with { Original = original with { Order = original.Order with { BranchId = Guid.NewGuid() } } } } },
            good with { Reservation = binding with { Capture = capture with { Original = original with { Order = original.Order with { CompanyId = Guid.NewGuid() } } } } },
            good with { Reservation = binding with { Capture = capture with { Original = original with { Order = original.Order with { AssignmentRevision = 99 } } } } },
            good with { Reservation = binding with { Capture = capture with { Original = original with { Order = original.Order with { AllocationRevision = 99 } } } } },
            good with { Reservation = binding with { Capture = capture with { Original = original with { Order = original.Order with { EmployeeRevision = 99 } } } } },
            good with { Reservation = binding with { Capture = capture with { Original = original with { Order = original.Order with { ProjectRevision = 99 } } } } }
        };
        foreach (var permit in wrong)
            Fails(Failure.Forbidden, () => ready.ProposeLink(permit, Now, f.Ready, f.Stored));
        var proposal = ready.ProposeLink(good, Now, f.Ready, f.Stored);
        var committed = f.Persisted(proposal);
        Fails(Failure.Forbidden, () => ready.ConfirmCommittedLink(good with { Active = false }, Now, f.Ready, f.Stored, committed));
        Assert.Equal(MediaAcceptanceStage.ReadyForLink, ready.Stage);
        var linked = ready.ConfirmCommittedLink(good, Now, f.Ready, f.Stored, committed);
        Fails(Failure.Forbidden, () => linked.Acceptance.ReplayLink(f.Permit(MediaAcceptanceAction.Replay) with { Active = false },
            Now, f.Ready, f.Stored, committed));
        Fails(Failure.Forbidden, () => MediaAcceptance.RecoverCommitted(binding,
            f.Permit(MediaAcceptanceAction.Replay) with { ExpiresAt = Now }, Now, f.Ready, f.Stored, committed));
        Assert.Equal(linked.Receipt, linked.Acceptance.ReplayLink(f.Permit(MediaAcceptanceAction.Replay), Now, f.Ready, f.Stored, committed));
    }
}
