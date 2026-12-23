using CraftOS.Context;
using CraftOS.Documents;
using CraftOS.Documents.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class MediaLinkReadbackTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);

    private sealed class Fixture
    {
        internal readonly byte[] Bytes = Convert.FromHexString("89504e470d0a1a0a0000000d49484452000000010000000108000000003a7e9b550000000a49444154789c63a8070000810080d394534a0000000049454e44ae426082");
        internal readonly MediaReservation Binding;
        internal readonly MediaDmsEvidence Ready;

        internal Fixture()
        {
            var order = new MediaOrder(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), 2, Guid.NewGuid(), 3, null, Guid.NewGuid(), 4, Guid.NewGuid(), Guid.NewGuid(), 5,
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var original = new MediaOriginal(order, Guid.NewGuid(), 1, "png", Bytes.Length, UploadRules.Hash(Bytes));
            Binding = new(new(original, Guid.NewGuid(), 2), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            Ready = new(new(order.TenantId, Binding.DocumentId, order.CustomerId, order.SiteId, order.ProjectId, null,
                    order.UserId, order.MembershipId, false, "Synthetische Aufnahme", Now.UtcDateTime, 1,
                    null, null, null, null, null),
                new(order.TenantId, Binding.VersionId, Binding.DocumentId, 1, "aufnahme.png", "png", Bytes.Length,
                    original.Digest, "ready", Now.UtcDateTime, order.UserId, Now.UtcDateTime),
                new(order.TenantId, Binding.VersionId, null),
                new(order.TenantId, Binding.VersionId, "SYNTHETISCHE AUFNAHME", Now.UtcDateTime));
        }

        internal MediaAcceptanceAuthority Permit(MediaAcceptanceAction action) =>
            new(Binding, action, 3, true, true, true, Now.AddMinutes(10));
        internal MediaCommittedLink Committed => new(Binding,
            new(Binding.DocumentId, Binding.VersionId, 1, Binding.Capture.Original.Digest, Binding.ObjectPath), Now);
        internal MediaLinkReadback Work(MediaAcceptanceAction action = MediaAcceptanceAction.Link) =>
            MediaLinkReadback.Prepare(Binding, Permit(action), Now, Ready,
                action == MediaAcceptanceAction.Replay ? Committed : null);
    }

    // Actual private temporary file: seeded only by this synthetic test,
    // never a product upload, scanner, real S3 or public filesystem path.
    private sealed class Files : IDocumentObjects, IDisposable
    {
        private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("craftos-media-readback-");
        internal List<(StorageAddress Address, int Size)> Reads { get; } = [];
        internal int Writes { get; private set; }
        private string PathFor(StorageAddress key) =>
            Path.Combine(root.FullName, $"{key.TenantId:N}-{key.DocumentId:N}-{key.VersionId:N}");
        internal void Seed(StorageAddress key, byte[] bytes) => File.WriteAllBytes(PathFor(key), bytes);
        internal void Remove(StorageAddress key) => File.Delete(PathFor(key));
        internal byte[] InspectFixture(StorageAddress key) => File.ReadAllBytes(PathFor(key));
        public Task Put(StorageAddress key, byte[] content, CancellationToken ct)
        {
            Writes++;
            throw new InvalidOperationException("Readback must not write an object.");
        }
        public async Task<byte[]> Get(StorageAddress key, int size, CancellationToken ct)
        {
            Reads.Add((key, size));
            return await File.ReadAllBytesAsync(PathFor(key), ct);
        }
        public void Dispose() => root.Delete(true);
    }

    // Malicious or failed narrow port can return arbitrary bytes or cancel.
    // Verification must not trust the provider's claimed size.
    private sealed class SyntheticPort(byte[]? bytes, Action? after = null) : IDocumentObjects
    {
        internal int Reads { get; private set; }
        internal int Writes { get; private set; }
        public Task Put(StorageAddress key, byte[] content, CancellationToken ct)
        {
            Writes++;
            throw new InvalidOperationException("Readback must not write an object.");
        }
        public Task<byte[]> Get(StorageAddress key, int size, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Reads++;
            after?.Invoke();
            return Task.FromResult(bytes!);
        }
    }

    [Fact]
    public async Task ExactPrivateFileReadbackOnlyPreparesLinkAndRepeatRequiresAnotherRead()
    {
        var f = new Fixture();
        var ct = TestContext.Current.CancellationToken;
        using var objects = new Files();
        objects.Seed(f.Binding.Address, f.Bytes);
        var work = f.Work();
        Assert.Throws<ModuleException>(() => work.Propose(f.Permit(MediaAcceptanceAction.Link), Now, f.Ready, ct));
        Assert.Empty(objects.Reads);
        var verified = await work.Read(objects, f.Permit(MediaAcceptanceAction.Link), Now.AddTicks(1), f.Ready, null, ct);
        var proposal = verified.Propose(f.Permit(MediaAcceptanceAction.Link), Now.AddTicks(2), f.Ready, ct);
        Assert.Equal(f.Binding, proposal.Reservation);
        Assert.Equal(f.Committed.Version, proposal.Version);
        Assert.Equal(new[] { (f.Binding.Address, f.Bytes.Length) }, objects.Reads.ToArray());
        Assert.Equal(0, objects.Writes);
        Assert.Equal(f.Bytes, objects.InspectFixture(f.Binding.Address));
        Assert.Throws<ModuleException>(() => verified.Propose(f.Permit(MediaAcceptanceAction.Link), Now.AddTicks(3), f.Ready, ct));
        Assert.Throws<ModuleException>(() => verified.Replay(f.Permit(MediaAcceptanceAction.Replay), Now.AddTicks(3), f.Ready, f.Committed, ct));

        // A later operation really rereads the file, never caches its bytes.
        objects.Remove(f.Binding.Address);
        var unavailable = await Assert.ThrowsAsync<ModuleException>(() => work.Read(objects,
            f.Permit(MediaAcceptanceAction.Link), Now.AddTicks(4), f.Ready, null, ct));
        Assert.Equal(Failure.Unavailable, unavailable.Failure);
        Assert.Equal(2, objects.Reads.Count);
        Assert.Equal(0, objects.Writes);
    }

    [Fact]
    public async Task LostResponseReplaysOnlyActualExactCommittedReceiptAfterEveryFreshRead()
    {
        var f = new Fixture();
        var ct = TestContext.Current.CancellationToken;
        using var objects = new Files();
        objects.Seed(f.Binding.Address, f.Bytes);
        var permit = f.Permit(MediaAcceptanceAction.Replay);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            // Different work instances emulate independent request handling.
            // Neither stores nor invents a receipt.
            var result = await f.Work(MediaAcceptanceAction.Replay).Read(objects, permit, Now, f.Ready, f.Committed, ct);
            var receipt = result.Replay(permit, Now.AddTicks(1), f.Ready, f.Committed, ct);
            Assert.Equal(f.Committed.Reservation, receipt.Reservation);
            Assert.Equal(f.Committed.Version, receipt.Version);
            Assert.Equal(f.Committed.CommittedAt, receipt.CommittedAt);
            Assert.Throws<ModuleException>(() => result.Replay(permit, Now.AddTicks(2), f.Ready, f.Committed, ct));
        }
        Assert.Equal(new[] { (f.Binding.Address, f.Bytes.Length), (f.Binding.Address, f.Bytes.Length) }, objects.Reads.ToArray());
        Assert.Equal(0, objects.Writes);
    }

    [Fact]
    public async Task NonReadyForeignUncommittedOrRevokedPreflightNeverReads()
    {
        var f = new Fixture();
        var ct = TestContext.Current.CancellationToken;
        var objects = new SyntheticPort(f.Bytes);
        var link = f.Permit(MediaAcceptanceAction.Link);
        var replay = f.Permit(MediaAcceptanceAction.Replay);
        foreach (var refused in new[]
        {
            f.Permit(MediaAcceptanceAction.Review), link with { Active = false },
            link with { MayReadDocuments = false }, link with { MayWriteDocuments = false },
            link with { ExpiresAt = Now }, link with { CurrentGrantRevision = 1 },
            link with { Reservation = f.Binding with { DocumentId = Guid.NewGuid() } }
        })
            Assert.Equal(Failure.Forbidden, Assert.Throws<ModuleException>(() =>
                MediaLinkReadback.Prepare(f.Binding, refused, Now, f.Ready)).Failure);
        foreach (var invalid in new[]
        {
            f.Ready with { Version = f.Ready.Version with { State = "pending", CheckedAt = null }, Index = null,
                Quarantine = f.Ready.Quarantine with { Content = f.Bytes } },
            f.Ready with { Version = f.Ready.Version with { State = "rejected" }, Index = null },
            f.Ready with { Index = null },
            f.Ready with { Quarantine = f.Ready.Quarantine with { Content = f.Bytes } },
            f.Ready with { Record = f.Ready.Record with { OwnerMembershipId = Guid.NewGuid() } },
            f.Ready with { Version = f.Ready.Version with { Id = Guid.NewGuid() } },
            f.Ready with { Version = f.Ready.Version with { Digest = new string('a',64) } }
        })
            Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() =>
                MediaLinkReadback.Prepare(f.Binding, link, Now, invalid)).Failure);
        Assert.Throws<ModuleException>(() => MediaLinkReadback.Prepare(f.Binding, replay, Now, f.Ready));
        Assert.Throws<ModuleException>(() => MediaLinkReadback.Prepare(f.Binding, link, Now, f.Ready, f.Committed));
        foreach (var invalid in new[]
        {
            f.Committed with { Version = f.Committed.Version with { ObjectPath =
                $"library/{f.Binding.Address.TenantId:D}/{Guid.NewGuid():D}/{f.Binding.VersionId:D}" } },
            f.Committed with { Version = f.Committed.Version with { Digest = new string('a',64) } },
            f.Committed with { Version = f.Committed.Version with { VersionId = Guid.NewGuid() } },
            f.Committed with { CommittedAt = Now.AddTicks(-1) },
            f.Committed with { CommittedAt = Now.AddTicks(1) }
        })
            Assert.Throws<ModuleException>(() => MediaLinkReadback.Prepare(f.Binding, replay, Now, f.Ready, invalid));
        // Even a legitimately prepared task cannot use cached authority at I/O.
        var work = f.Work();
        Assert.Throws<ModuleException>(() => MediaLinkReadback.Prepare(f.Binding, link, Now.ToOffset(TimeSpan.FromHours(1)), f.Ready));
        await Assert.ThrowsAsync<ModuleException>(() => work.Read(objects, link with { Active = false }, Now, f.Ready, null, ct));
        await Assert.ThrowsAsync<ModuleException>(() => work.Read(objects, link with { CurrentGrantRevision = 4 }, Now, f.Ready, null, ct));
        await Assert.ThrowsAsync<ModuleException>(() => work.Read(objects, link, Now.AddTicks(-1), f.Ready, null, ct));
        await Assert.ThrowsAsync<ModuleException>(() => work.Read(objects, link, Now.AddMinutes(10), f.Ready, null, ct));
        await Assert.ThrowsAsync<ModuleException>(() => work.Read(objects, link, Now,
            f.Ready with { Record = f.Ready.Record with { Title = "Anderer Stand" } }, null, ct));
        Assert.Equal(0, objects.Reads);
        Assert.Equal(0, objects.Writes);
    }

    [Fact]
    public async Task TruncatedExtraCorruptMissingAndCanceledObjectNeverBecomesVerified()
    {
        var f = new Fixture();
        var ct = TestContext.Current.CancellationToken;
        var permit = f.Permit(MediaAcceptanceAction.Link);
        var work = f.Work();
        var corrupt = f.Bytes.ToArray();
        corrupt[^1] ^= 1;
        foreach (var bytes in new byte[]?[] { null, [], f.Bytes[..^1], [..f.Bytes,0], corrupt, new byte[MediaTransfer.MaximumSize + 1] })
        {
            var objects = new SyntheticPort(bytes);
            var fail = await Assert.ThrowsAsync<ModuleException>(() => work.Read(objects, permit, Now, f.Ready, null, ct));
            Assert.Equal(Failure.Unavailable, fail.Failure);
            Assert.Equal(1, objects.Reads);
            Assert.Equal(0, objects.Writes);
        }
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var late = new SyntheticPort(f.Bytes, canceled.Cancel);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work.Read(late, permit, Now, f.Ready, null, canceled.Token));
        Assert.Equal(1, late.Reads);
        var early = new SyntheticPort(f.Bytes);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work.Read(early, permit, Now, f.Ready, null, canceled.Token));
        Assert.Equal(0, early.Reads);
    }

    [Fact]
    public async Task DetachedReadbackDoesNotSurviveKnownLossOrChangeBeforeFinalDecision()
    {
        var f = new Fixture();
        var ct = TestContext.Current.CancellationToken;
        var link = f.Permit(MediaAcceptanceAction.Link);
        var work = f.Work();
        var objects = new SyntheticPort(f.Bytes.ToArray());
        foreach (var refused in new[]
        {
            link with { Active = false }, link with { MayWriteDocuments = false },
            link with { CurrentGrantRevision = 4 }, link with { ExpiresAt = Now.AddMinutes(11) }
        })
        {
            var read = await work.Read(objects, link, Now, f.Ready, null, ct);
            Assert.Throws<ModuleException>(() => read.Propose(refused, Now.AddTicks(1), f.Ready, ct));
            // Failed final validation seals this ephemeral result; a later
            // attempt must read again under genuinely current authority.
            Assert.Throws<ModuleException>(() => read.Propose(link, Now.AddTicks(2), f.Ready, ct));
        }
        foreach (var changed in new[]
        {
            f.Ready with { Record = f.Ready.Record with { Title = "Anderer Stand" } },
            f.Ready with { Index = null }
        })
        {
            var read = await work.Read(objects, link, Now, f.Ready, null, ct);
            Assert.Throws<ModuleException>(() => read.Propose(link, Now.AddTicks(1), changed, ct));
        }
        var expired = await work.Read(objects, link, Now, f.Ready, null, ct);
        Assert.Throws<ModuleException>(() => expired.Propose(link, Now.AddMinutes(10), f.Ready, ct));
        var rollback = await work.Read(objects, link, Now.AddTicks(2), f.Ready, null, ct);
        Assert.Throws<ModuleException>(() => rollback.Propose(link, Now.AddTicks(1), f.Ready, ct));

        var replay = f.Permit(MediaAcceptanceAction.Replay);
        var old = await f.Work(MediaAcceptanceAction.Replay).Read(objects, replay, Now, f.Ready, f.Committed, ct);
        Assert.Throws<ModuleException>(() => old.Replay(replay, Now.AddTicks(2), f.Ready,
            f.Committed with { CommittedAt = Now.AddTicks(1) }, ct));
        Assert.Throws<ModuleException>(() => old.Replay(replay, Now.AddTicks(3), f.Ready, f.Committed, ct));
        Assert.Equal(0, objects.Writes);
    }

    [Fact]
    public async Task MatchingDigestOfNonPngBytesStillFailsAndCanceledFinalCannotBeReused()
    {
        var f = new Fixture();
        var ct = TestContext.Current.CancellationToken;
        var malformed = new byte[f.Bytes.Length];
        var digest = UploadRules.Hash(malformed);
        var binding = f.Binding with { Capture = f.Binding.Capture with
            { Original = f.Binding.Capture.Original with { Digest = digest } } };
        var evidence = f.Ready with { Version = f.Ready.Version with { Digest = digest } };
        var authority = f.Permit(MediaAcceptanceAction.Link) with { Reservation = binding };
        var objects = new SyntheticPort(malformed);
        var bad = await Assert.ThrowsAsync<ModuleException>(() => MediaLinkReadback.Prepare(binding, authority, Now, evidence)
            .Read(objects, authority, Now, evidence, null, ct));
        Assert.Equal(Failure.Unavailable, bad.Failure);
        Assert.Equal(1, objects.Reads);
        var permit = f.Permit(MediaAcceptanceAction.Link);
        var verified = await f.Work().Read(new SyntheticPort(f.Bytes), permit, Now, f.Ready, null, ct);
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(ct);
        canceled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => verified.Propose(permit, Now, f.Ready, canceled.Token));
        Assert.Throws<ModuleException>(() => verified.Propose(permit, Now, f.Ready, ct));
    }

    [Fact]
    public async Task ProviderOwnedArrayCannotMutateVerifiedPrivateCopy()
    {
        var f = new Fixture();
        var ct = TestContext.Current.CancellationToken;
        var bytes = f.Bytes.ToArray();
        var provider = new SyntheticPort(bytes);
        var permit = f.Permit(MediaAcceptanceAction.Link);
        var read = await f.Work().Read(provider, permit, Now, f.Ready, null, ct);
        bytes[0] ^= 1;
        var proposal = read.Propose(permit, Now, f.Ready, ct);
        Assert.Equal(f.Committed.Version, proposal.Version);
        Assert.Equal(1, provider.Reads);
        Assert.Equal(0, provider.Writes);
    }
}
