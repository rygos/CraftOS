using CraftOS.Context;
using CraftOS.Documents;
using CraftOS.Documents.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class MediaDocumentReviewTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);

    private sealed class Fixture
    {
        internal readonly byte[] Bytes = Convert.FromHexString("89504e470d0a1a0a0000000d49484452000000010000000108000000003a7e9b550000000a49444154789c63a8070000810080d394534a0000000049454e44ae426082");
        internal readonly MediaReservation Binding;
        internal readonly MediaAcceptance Received;
        internal readonly MediaDmsEvidence Pending;

        internal Fixture()
        {
            var order = new MediaOrder(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), 2, Guid.NewGuid(), 3, null, Guid.NewGuid(), 4, Guid.NewGuid(), Guid.NewGuid(), 5,
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var original = new MediaOriginal(order, Guid.NewGuid(), 1, "png", Bytes.Length, UploadRules.Hash(Bytes));
            Binding = new(new(original, Guid.NewGuid(), 2), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            using var staging = new MemoryStream();
            var transferPermit = new MediaPermit(original, true, Now.AddMinutes(10));
            var transfer = MediaTransfer.Start(original, transferPermit, Now, staging)
                .Receive(transferPermit, Now, staging, new(original, 0, Bytes, original.Digest));
            Received = MediaAcceptance.Reserve(Binding, Permit(MediaAcceptanceAction.Receive), Now, transfer, staging);
            Pending = new(new(order.TenantId, Binding.DocumentId, order.CustomerId, order.SiteId, order.ProjectId, null,
                    order.UserId, order.MembershipId, false, "Synthetische Aufnahme", Now.UtcDateTime, 1,
                    null, null, null, null, null),
                new(order.TenantId, Binding.VersionId, Binding.DocumentId, 1, "aufnahme.png", "png", Bytes.Length,
                    original.Digest, "pending", null, order.UserId, Now.UtcDateTime),
                new(order.TenantId, Binding.VersionId, Bytes.ToArray()), null);
        }

        internal MediaAcceptanceAuthority Permit(MediaAcceptanceAction action) =>
            new(Binding, action, 3, true, true, true, Now.AddMinutes(10));

        internal MediaDocumentReview Work => MediaDocumentReview.Prepare(Received, Permit(MediaAcceptanceAction.Review), Now, Pending);

        internal MediaDmsEvidence Released => Pending with
        {
            Version = Pending.Version with { State = "ready", CheckedAt = Now.UtcDateTime },
            Quarantine = Pending.Quarantine with { Content = null },
            Index = new(Pending.Record.TenantId, Binding.VersionId, Pending.Record.Title, Now.UtcDateTime)
        };
    }

    // Synthetic outcome provider, deliberately NOT a real malware scan.
    private sealed class Scanner(ScanOutcome verdict) : IUploadScanner
    {
        internal int Calls { get; private set; }
        internal byte[]? Input { get; private set; }
        internal byte[]? Borrowed { get; private set; }
        internal bool Mutate { get; init; }
        internal Action? BeforeReturn { get; init; }
        public Task<ScanOutcome> Check(byte[] content, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Calls++;
            Input = content.ToArray();
            Borrowed = content;
            if (Mutate) content[0] ^= 1;
            BeforeReturn?.Invoke();
            return Task.FromResult(verdict);
        }
    }

    // Actual private filesystem write/read through the same narrow object
    // port. No claim of production S3 adapter or malware scanner proof.
    private sealed class Files : IDocumentObjects, IDisposable
    {
        private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("craftos-media-object-");
        internal List<StorageAddress> Writes { get; } = [];
        internal List<StorageAddress> Reads { get; } = [];
        internal bool Unavailable { get; init; }
        internal bool Corrupt { get; init; }
        internal Func<byte[], byte[]>? ReadResponse { get; init; }
        internal Action? AfterPut { get; init; }
        internal Action<byte[]>? AfterRead { get; init; }
        internal byte[]? Borrowed { get; private set; }
        private string PathFor(StorageAddress key) => Path.Combine(root.FullName, $"{key.TenantId:N}-{key.DocumentId:N}-{key.VersionId:N}");
        public async Task Put(StorageAddress key, byte[] content, CancellationToken ct)
        {
            Writes.Add(key);
            Borrowed = content;
            if (Unavailable) throw ModuleException.Unavailable();
            await File.WriteAllBytesAsync(PathFor(key), content, ct);
            AfterPut?.Invoke();
        }
        public async Task<byte[]> Get(StorageAddress key, int size, CancellationToken ct)
        {
            Reads.Add(key);
            var contents = await File.ReadAllBytesAsync(PathFor(key), ct);
            if (Corrupt) contents[^1] ^= 1;
            AfterRead?.Invoke(Borrowed!);
            return ReadResponse is null ? contents : ReadResponse(contents);
        }
        public void Dispose() => root.Delete(true);
    }

    [Fact]
    public async Task CleanScanAndExactObjectReadbackOnlyPrepareReleaseUnderFreshAuthority()
    {
        var f = new Fixture();
        var expected = new StorageAddress(f.Binding.Capture.Original.Order.TenantId, f.Binding.DocumentId, f.Binding.VersionId);
        var scanner = new Scanner(ScanOutcome.Clean);
        using var objects = new Files();
        var work = f.Work;
        // A caller cannot change the prepared immutable copy during the I/O.
        f.Pending.Quarantine.Content![0] ^= 1;
        var result = await work.Inspect(scanner, objects, TestContext.Current.CancellationToken);
        Assert.Equal(f.Binding, result.Reservation);
        Assert.Equal(ScanOutcome.Clean, result.State);
        Assert.Equal(f.Bytes, scanner.Input);
        Assert.Equal([expected], objects.Writes);
        Assert.Equal([expected], objects.Reads);
        Assert.Equal(expected, result.Stored!.Address);
        Assert.Equal(f.Bytes, result.Stored.Content.ToArray());
        var retry = await work.Inspect(scanner, objects, TestContext.Current.CancellationToken);
        Assert.Equal(result.Stored.Content.ToArray(), retry.Stored!.Content.ToArray());
        Assert.Equal([expected, expected], objects.Writes);
        Assert.Equal([expected, expected], objects.Reads);
        Assert.Equal(MediaAcceptanceStage.Received, f.Received.Stage);
        var denied = Assert.Throws<ModuleException>(() => f.Received.ObserveDms(f.Permit(MediaAcceptanceAction.Review) with
            { Active = false }, Now, f.Released, result.Stored));
        Assert.Equal(Failure.Forbidden, denied.Failure);
        var ready = f.Received.ObserveDms(f.Permit(MediaAcceptanceAction.Review), Now, f.Released, result.Stored);
        Assert.Equal(MediaAcceptanceStage.ReadyForLink, ready.Stage);
        // A scanned, read-back document is still not an explicit link or a receipt.
        Assert.Throws<ModuleException>(() => ready.ReplayLink(f.Permit(MediaAcceptanceAction.Replay), Now,
            f.Released, result.Stored, new(f.Binding, new(f.Binding.DocumentId, f.Binding.VersionId, 1,
                f.Binding.Capture.Original.Digest, f.Binding.ObjectPath), Now)));
    }

    [Theory]
    [InlineData(ScanOutcome.Rejected)]
    [InlineData(ScanOutcome.Unavailable)]
    public async Task ScannerFailureNeverWritesObjectOrClaimsRelease(ScanOutcome state)
    {
        var f = new Fixture();
        using var objects = new Files();
        var work = f.Work;
        var scanner = new Scanner(state);
        var result = await work.Inspect(scanner, objects, TestContext.Current.CancellationToken);
        Assert.Equal(state, result.State);
        Assert.Null(result.Stored);
        Assert.Empty(objects.Writes);
        Assert.Empty(objects.Reads);
        Assert.Equal(f.Bytes, f.Pending.Quarantine.Content);
        Assert.Equal(MediaAcceptanceStage.Received, f.Received.Stage);
    }

    private static void AssertScanStopped(Fixture f, Scanner scanner, Files objects)
    {
        Assert.Equal(1, scanner.Calls);
        Assert.Equal(f.Bytes, scanner.Input);
        Assert.Empty(objects.Writes);
        Assert.Empty(objects.Reads);
        Assert.Equal(f.Binding, f.Received.Reservation);
        Assert.Equal(MediaAcceptanceStage.Received, f.Received.Stage);
        Assert.Equal(f.Bytes, f.Pending.Quarantine.Content);
    }

    [Fact]
    public async Task ScannerExceptionPropagatesBeforeObjectAccess()
    {
        var f = new Fixture();
        using var objects = new Files();
        var failure = new InvalidOperationException("Synthetic scanner failure");
        var scanner = new Scanner(ScanOutcome.Clean) { BeforeReturn = () => throw failure };
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            f.Work.Inspect(scanner, objects, TestContext.Current.CancellationToken));
        Assert.Same(failure, error);
        AssertScanStopped(f, scanner, objects);
    }

    [Fact]
    public async Task UnknownScanOutcomeConflictsBeforeObjectAccess()
    {
        var f = new Fixture();
        using var objects = new Files();
        var scanner = new Scanner((ScanOutcome)int.MaxValue);
        var error = await Assert.ThrowsAsync<ModuleException>(() =>
            f.Work.Inspect(scanner, objects, TestContext.Current.CancellationToken));
        Assert.Equal(Failure.Conflict, error.Failure);
        AssertScanStopped(f, scanner, objects);
    }

    [Fact]
    public async Task CancellationDuringScanOverridesCleanVerdictBeforeObjectAccess()
    {
        var f = new Fixture();
        using var objects = new Files();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var scanner = new Scanner(ScanOutcome.Clean) { BeforeReturn = cancel.Cancel };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Work.Inspect(scanner, objects, cancel.Token));
        AssertScanStopped(f, scanner, objects);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NullOrShortResponseAfterFileReadIsUnavailable(bool missing)
    {
        var f = new Fixture();
        // Simulate a broken port returning null despite its non-nullable contract.
        using var objects = new Files { ReadResponse = bytes => missing ? null! : bytes[..^1] };
        var result = await f.Work.Inspect(new Scanner(ScanOutcome.Clean), objects, TestContext.Current.CancellationToken);
        Assert.Equal([f.Binding.Address], objects.Writes);
        Assert.Equal([f.Binding.Address], objects.Reads);
        Assert.Equal(ScanOutcome.Unavailable, result.State);
        Assert.Null(result.Stored);
        Assert.Equal(f.Binding, result.Reservation);
        Assert.Equal(f.Binding, f.Received.Reservation);
        Assert.Equal(MediaAcceptanceStage.Received, f.Received.Stage);
        Assert.Equal(f.Bytes, f.Pending.Quarantine.Content);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task MissingOrCorruptObjectReadbackIsUnavailable(bool unavailable, bool corrupt)
    {
        var f = new Fixture();
        using var objects = new Files { Unavailable = unavailable, Corrupt = corrupt };
        var result = await f.Work.Inspect(new Scanner(ScanOutcome.Clean), objects, TestContext.Current.CancellationToken);
        Assert.Equal(ScanOutcome.Unavailable, result.State);
        Assert.Null(result.Stored);
        Assert.Single(objects.Writes);
        Assert.Equal(unavailable ? 0 : 1, objects.Reads.Count);
        Assert.Equal(f.Bytes, f.Pending.Quarantine.Content);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LateInputMutationCannotProduceACleanOutcomeEvenWithMatchingFile(bool scanBuffer)
    {
        var f = new Fixture();
        var scanner = new Scanner(ScanOutcome.Clean);
        var work = f.Work;
        using var objects = new Files { AfterRead = written => (scanBuffer ? scanner.Borrowed! : written)[0] ^= 1 };
        var error = await Assert.ThrowsAsync<ModuleException>(() => work.Inspect(scanner, objects,
            TestContext.Current.CancellationToken));
        Assert.Equal(Failure.Conflict, error.Failure);
        Assert.Equal([f.Binding.Address], objects.Writes);
        Assert.Equal([f.Binding.Address], objects.Reads);
        Assert.Equal(f.Bytes, f.Pending.Quarantine.Content);
        Assert.Equal(MediaAcceptanceStage.Received, f.Received.Stage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationInsideObjectPortNeverPublishesClean(bool afterPut)
    {
        var f = new Fixture();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var objects = new Files
        {
            AfterPut = afterPut ? cancel.Cancel : null,
            AfterRead = afterPut ? null : _ => cancel.Cancel()
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            f.Work.Inspect(new Scanner(ScanOutcome.Clean), objects, cancel.Token));
        Assert.Equal([f.Binding.Address], objects.Writes);
        Assert.Equal(afterPut ? 0 : 1, objects.Reads.Count);
        Assert.Equal(MediaAcceptanceStage.Received, f.Received.Stage);
        Assert.Equal(f.Bytes, f.Pending.Quarantine.Content);
    }

    [Fact]
    public async Task ExactCurrentAuthorityAndImmutableQuarantineRequiredBeforeExternalWork()
    {
        var f = new Fixture();
        foreach (var refused in new[]
        {
            f.Permit(MediaAcceptanceAction.Receive),
            f.Permit(MediaAcceptanceAction.Review) with { Active = false },
            f.Permit(MediaAcceptanceAction.Review) with { MayReadDocuments = false },
            f.Permit(MediaAcceptanceAction.Review) with { MayWriteDocuments = false },
            f.Permit(MediaAcceptanceAction.Review) with { ExpiresAt = Now },
            f.Permit(MediaAcceptanceAction.Review) with { Reservation = f.Binding with { Capture = f.Binding.Capture with { DeviceId = Guid.NewGuid() } } }
        })
            Assert.Equal(Failure.Forbidden, Assert.Throws<ModuleException>(() =>
                MediaDocumentReview.Prepare(f.Received, refused, Now, f.Pending)).Failure);
        Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() =>
            MediaDocumentReview.Prepare(f.Received, f.Permit(MediaAcceptanceAction.Review), Now,
                f.Pending with { Quarantine = f.Pending.Quarantine with { Content = new byte[f.Bytes.Length] } })).Failure);
        using var objects = new Files();
        var scanner = new Scanner(ScanOutcome.Clean) { Mutate = true };
        var tampered = await Assert.ThrowsAsync<ModuleException>(() => f.Work.Inspect(scanner, objects,
            TestContext.Current.CancellationToken));
        Assert.Equal(Failure.Conflict, tampered.Failure);
        Assert.Empty(objects.Writes);
        Assert.Equal(f.Bytes, f.Pending.Quarantine.Content);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Work.Inspect(scanner, objects, cancellation.Token));
        Assert.Equal(1, scanner.Calls);
    }
}
