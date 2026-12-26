global using Microsoft.Extensions.Configuration;
global using Microsoft.Extensions.Hosting;
using System.Text.Json;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using CraftOS.Context;
using CraftOS.Documents;
using CraftOS.Documents.Contracts.V1;
using Microsoft.Extensions.FileProviders;
using Xunit;

namespace CraftOS.Host.Tests;

// Opt-in only in the disposable, loopback-only fixture. The transfer, clamd,
// object service and readback are real. DMS snapshots and authority are test
// inputs, not a database transaction, a mobile login or a server receipt.
public sealed class MobileMediaObjectProbe
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);
    private const string Service = "http://127.0.0.1:8333";
    private const string FileName = "/tmp/s3.json";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = nameof(MobileMediaObjectProbe);
        public string ContentRootPath { get; set; } = "/tmp";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IConfiguration Settings(bool fixture = true, bool marked = false) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CRAFTOS_DOCUMENT_S3_FILE"] = FileName,
            ["CRAFTOS_DOCUMENT_S3_URL"] = Service,
            ["CRAFTOS_CLAMD_SOCKET"] = Environment.GetEnvironmentVariable(marked ? "CRAFTOS_QA_PNG_SOCKET" : "CRAFTOS_CLAMD_SOCKET"),
            ["CRAFTOS_DEV_ACCOUNTS"] = fixture ? "inert-fixture-only" : null,
            ["CRAFTOS_CLAMD_FIXTURE"] = fixture ? "synthetic-hsb" : null
        }).Build();

    // Inspect the bucket independently of the adapter's private Key() implementation.
    private static async Task<List<S3Object>> Inventory()
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(FileName));
        var identity = json.RootElement.GetProperty("identities")[0].GetProperty("credentials")[0];
        using var client = new AmazonS3Client(new BasicAWSCredentials(identity.GetProperty("accessKey").GetString(),
            identity.GetProperty("secretKey").GetString()), new AmazonS3Config
        {
            ServiceURL = Service, AuthenticationRegion = "us-east-1", ForcePathStyle = true,
            AllowAutoRedirect = false, MaxErrorRetry = 0, Timeout = TimeSpan.FromSeconds(10)
        });
        var result = await client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = "craftos-dev" }, Ct);
        Assert.False(result.IsTruncated);
        return result.S3Objects ?? [];
    }

    private static void Denied(Failure failure, Action act) =>
        Assert.Equal(failure, Assert.Throws<ModuleException>(act).Failure);

    private sealed class Original
    {
        // Same valid padded PNG as MediaTransferTests. Its digest is a fixed test vector.
        public readonly byte[] Bytes = [
            .. Convert.FromHexString("89504e470d0a1a0a0000000d49484452000000010000000108000000003a7e9b55"),
            .. Convert.FromHexString("00020000744558744e6f746500"),
            .. Enumerable.Repeat((byte)'a', 131072 - 5), .. Convert.FromHexString("939f202a"),
            .. Convert.FromHexString("0000000a49444154789c63a8070000810080d394534a0000000049454e44ae426082")];
        public readonly MediaReservation Binding;
        public readonly MediaAcceptance Received;
        public readonly MediaDmsEvidence Pending;
        public Original(bool marked = false)
        {
            if (marked) Bytes = File.ReadAllBytes("/tmp/marked.png");
            var o = new MediaOrder(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), 2, Guid.NewGuid(), 3, null, Guid.NewGuid(), 4, Guid.NewGuid(), Guid.NewGuid(), 5,
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var source = new MediaOriginal(o, Guid.NewGuid(), 1, "png", Bytes.Length, UploadRules.Hash(Bytes));
            Assert.Equal(marked ? "0a594597c65da8c5c5c10fbdd78e2545730602f170911ecc9fd59a3963051b49"
                : "d9f6f55a8231357051d6ae0df016475ae3426902bb2d1c8a25aa6e328320f172", source.Digest);
            Binding = new(new(source, Guid.NewGuid(), 2), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            Received = Transfer(source);
            Pending = new(new(o.TenantId, Binding.DocumentId, o.CustomerId, o.SiteId, o.ProjectId, null, o.UserId,
                    o.MembershipId, false, "Synthetic", Now.UtcDateTime, 1, null, null, null, null, null),
                new(o.TenantId, Binding.VersionId, Binding.DocumentId, 1, "synthetic.png", "png", Bytes.Length,
                    source.Digest, "pending", null, o.UserId, Now.UtcDateTime),
                new(o.TenantId, Binding.VersionId, Bytes.ToArray()), null);
        }

        private MediaAcceptance Transfer(MediaOriginal source)
        {
            var permit = new MediaPermit(source, true, Now.AddMinutes(10));
            var receive = Permit(MediaAcceptanceAction.Receive);
            var path = Path.Combine("/tmp", Binding.LinkId.ToString("N"));
            const int block = MediaTransfer.BlockSize;
            MediaBlock Part(int offset)
            {
                var content = Bytes[offset..Math.Min(Bytes.Length, offset + block)];
                return new(source, offset, content, UploadRules.Hash(content));
            }

            string checkpoint;
            using (var stream = File.Open(path, FileMode.CreateNew))
            {
                var first = MediaTransfer.Start(source, permit, Now, stream).Receive(permit, Now, stream, Part(0));
                checkpoint = JsonSerializer.Serialize(first);
                stream.Write(Bytes.AsSpan(block, 19));
            }
            using var reopened = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var restart = JsonSerializer.Deserialize<MediaTransfer>(checkpoint)!;
            Assert.False(restart.Verify(permit, Now, reopened));
            Denied(Failure.Conflict, () => MediaAcceptance.Reserve(Binding, receive, Now, restart, reopened));
            Assert.Equal(restart, restart.Receive(permit, Now, reopened, Part(0)));
            var done = restart.Receive(permit, Now, reopened, Part(block))
                .Receive(permit, Now, reopened, Part(block * 2));
            var received = MediaAcceptance.Reserve(Binding, receive, Now, done, reopened);
            Assert.Equal(Binding.Capture, received.ConfirmBytes(receive, Now, done, reopened));
            Assert.Equal(MediaAcceptanceStage.Received, received.Stage);
            return received;
        }

        public MediaDmsEvidence Ready => Pending with
        {
            Version = Pending.Version with { State = "ready", CheckedAt = Now.UtcDateTime },
            Quarantine = Pending.Quarantine with { Content = null },
            Index = new(Pending.Record.TenantId, Binding.VersionId, Pending.Record.Title, Now.UtcDateTime)
        };
        public MediaAcceptanceAuthority Permit(MediaAcceptanceAction action) =>
            new(Binding, action, 3, true, true, true, Now.AddMinutes(10));
        public MediaCommittedLink Committed => new(Binding,
            new(Binding.DocumentId, Binding.VersionId, 1, Pending.Version.Digest, Binding.ObjectPath), Now);
        public Task<MediaLinkReadback> Read(IDocumentObjects store, MediaAcceptanceAuthority permit,
            CancellationToken ct)
        {
            var committed = permit.Action == MediaAcceptanceAction.Replay ? Committed : null;
            var ready = Ready;
            return MediaLinkReadback.Prepare(Binding, permit, Now, ready, committed)
                .Read(store, permit, Now, ready, committed, ct);
        }

        public MediaDocumentReview Prepare(MediaDmsEvidence snapshot) =>
            MediaDocumentReview.Prepare(Received, Permit(MediaAcceptanceAction.Review), Now, snapshot);

        public async Task<MediaStoredObject> Upload(IDocumentObjects store)
        {
            var result = await Prepare(Pending).Inspect(new ClamScanner(Settings(), new TestEnvironment()), store, Ct);
            Assert.Equal(ScanOutcome.Clean, result.State);
            Assert.Equal(Binding, result.Reservation);
            Assert.NotNull(result.Stored);
            Assert.Equal(Binding.Address, result.Stored.Address);
            Assert.Equal(Bytes, result.Stored.Content.ToArray());
            return result.Stored;
        }
    }

    [Fact(Explicit = true)]
    public async Task QuarantineScanAndCanonicalObject()
    {
        var f = new Original();
        using var store = new DocumentObjects(Settings(), new TestEnvironment());
        var prior = await Inventory();
        var scanner = new ClamScanner(Settings(), new TestEnvironment());
        Assert.Equal(ScanOutcome.Rejected, await scanner.Check(File.ReadAllBytes("/tmp/marker"), Ct));
        // The inert hash fixture cannot satisfy the normal current-definition check.
        var unavailable = await f.Prepare(f.Pending).Inspect(
            new ClamScanner(Settings(false), new TestEnvironment()), store, Ct);
        Assert.Equal(ScanOutcome.Unavailable, unavailable.State);
        Assert.Null(unavailable.Stored);

        var wrong = f.Bytes.ToArray();
        wrong[100] ^= 1;
        foreach (var body in new[] { wrong, f.Bytes[..^1] })
            Denied(Failure.Conflict, () => f.Prepare(f.Pending with
                { Quarantine = f.Pending.Quarantine with { Content = body } }));
        Denied(Failure.Conflict, () => f.Prepare(f.Pending with
            { Version = f.Pending.Version with { Id = Guid.NewGuid() } }));
        Assert.Equal(prior.Select(x => x.Key), (await Inventory()).Select(x => x.Key));

        var stored = await f.Upload(store);
        await f.Upload(store);
        var after = await Inventory();
        Assert.Empty(prior.Select(x => x.Key).Except(after.Select(x => x.Key)));
        var entry = Assert.Single(after, item => prior.All(other => other.Key != item.Key));
        var key = entry.Key;
        Assert.Equal((long)f.Bytes.Length, entry.Size);
        var address = f.Binding.Address;
        Assert.Equal($"library/{address.TenantId:D}/{address.DocumentId:D}/{address.VersionId:D}", key);
        Assert.Equal(f.Binding.ObjectPath, key);
        Assert.Equal(f.Pending.Version.Digest, UploadRules.Hash(await store.Get(address, f.Bytes.Length, Ct)));
        Assert.Equal(f.Bytes, f.Pending.Quarantine.Content);
        var review = f.Permit(MediaAcceptanceAction.Review);
        Denied(Failure.Conflict, () => f.Received.ObserveDms(review, Now, f.Pending, stored));
        Denied(Failure.Conflict, () => f.Received.ObserveDms(review, Now, f.Ready with { Index = null }, stored));
        Assert.Equal(MediaAcceptanceStage.ReadyForLink, f.Received.ObserveDms(review, Now, f.Ready, stored).Stage);
    }

    [Fact(Explicit = true)]
    public async Task RejectedPngLeavesNoObjectAndPreservesPriorOriginal()
    {
        using var store = new DocumentObjects(Settings(), new TestEnvironment());
        var kept = new Original();
        await kept.Upload(store);
        var before = await Inventory();
        Assert.Contains(before, entry => entry.Key == kept.Binding.ObjectPath);

        // The original clamd fixture matches the exact text file. Text cannot be
        // transferred as mobile media, even if a caller labels those bytes PNG.
        var marker = File.ReadAllBytes("/tmp/marker");
        var raw = kept.Binding.Capture.Original with
        {
            MediaId = Guid.NewGuid(), Format = "txt", Size = marker.Length, Digest = UploadRules.Hash(marker)
        };
        using var stage = new MemoryStream();
        var permit = new MediaPermit(raw, true, Now.AddMinutes(10));
        Denied(Failure.Invalid, () => MediaTransfer.Start(raw, permit, Now, stage));
        var mislabeled = raw with { Format = "png" };
        permit = permit with { Original = mislabeled };
        var start = MediaTransfer.Start(mislabeled, permit, Now, stage);
        Denied(Failure.Invalid, () => start.Receive(permit, Now, stage, new(mislabeled, 0, marker, raw.Digest)));

        // Only the second real daemon knows the exact hash of the valid PNG
        // carrying the text. Neither scanner's return value is substituted.
        var blocked = new Original(marked: true);
        Assert.True(blocked.Bytes.AsSpan().IndexOf(marker) >= 0);
        Assert.Equal(ScanOutcome.Clean, await new ClamScanner(Settings(), new TestEnvironment()).Check(blocked.Bytes, Ct));
        var scanner = new ClamScanner(Settings(marked: true), new TestEnvironment());
        Assert.Equal(ScanOutcome.Clean, await scanner.Check(kept.Bytes, Ct));
        var result = await blocked.Prepare(blocked.Pending).Inspect(scanner, store, Ct);
        Assert.Equal(ScanOutcome.Rejected, result.State);
        Assert.Equal(blocked.Binding, result.Reservation);
        Assert.Null(result.Stored);
        Assert.Equal(blocked.Bytes, blocked.Pending.Quarantine.Content);
        Denied(Failure.Conflict, () => MediaLinkReadback.Prepare(blocked.Binding,
            blocked.Permit(MediaAcceptanceAction.Link), Now, blocked.Pending));

        var after = await Inventory();
        Assert.DoesNotContain(after, entry => entry.Key == blocked.Binding.ObjectPath);
        Assert.Equal(before.Select(x => (x.Key, x.Size, x.ETag)), after.Select(x => (x.Key, x.Size, x.ETag)));
        Assert.Equal(kept.Bytes, await store.Get(kept.Binding.Address, kept.Bytes.Length, Ct));
    }

    [Fact(Explicit = true)]
    public async Task ProposalAndReplayBindExistingExactEvidence()
    {
        var f = new Original();
        using var store = new DocumentObjects(Settings(), new TestEnvironment());
        await f.Upload(store);
        var before = await Inventory();
        var link = f.Permit(MediaAcceptanceAction.Link);
        var read = await f.Read(store, link, Ct);
        var proposal = read.Propose(link, Now, f.Ready, Ct);
        var row = f.Committed; // Synthetic, not created by proposing a link.
        Assert.Equal(row.Version, proposal.Version);
        Assert.Equal(row.Reservation, proposal.Reservation);
        Denied(Failure.Conflict, () => read.Propose(link, Now, f.Ready, Ct));
        var replay = f.Permit(MediaAcceptanceAction.Replay);
        Denied(Failure.Conflict, () => MediaLinkReadback.Prepare(f.Binding, replay, Now, f.Ready));
        foreach (var altered in new[]
        {
            row with { Version = row.Version with { ObjectPath = "library/other" } },
            row with { Version = row.Version with { Digest = new string('a', 64) } },
            row with { Version = row.Version with { VersionId = Guid.NewGuid() } },
            row with { Reservation = f.Binding with { LinkId = Guid.NewGuid() } }
        })
            Denied(Failure.Conflict, () => MediaLinkReadback.Prepare(f.Binding, replay, Now, f.Ready, altered));
        var old = await f.Read(store, replay, Ct);
        Denied(Failure.Conflict, () => old.Replay(replay, Now.AddTicks(2), f.Ready,
            row with { CommittedAt = Now.AddTicks(1) }, Ct));
        Denied(Failure.Conflict, () => old.Replay(replay, Now, f.Ready, row, Ct));
        for (var i = 0; i < 2; i++)
        {
            using var fresh = new DocumentObjects(Settings(), new TestEnvironment());
            var verified = await f.Read(fresh, replay, Ct);
            Assert.Equal(new MediaLinkReceipt(f.Binding, row.Version, row.CommittedAt),
                verified.Replay(replay, Now, f.Ready, row, Ct));
            Denied(Failure.Conflict, () => verified.Replay(replay, Now, f.Ready, row, Ct));
        }
        Assert.Equal(before.Select(x => (x.Key, x.Size, x.ETag)),
            (await Inventory()).Select(x => (x.Key, x.Size, x.ETag)));
        Assert.Equal(f.Bytes, await store.Get(f.Binding.Address, f.Bytes.Length, Ct));
    }

    [Fact(Explicit = true)]
    public async Task MissingTruncatedOrChangedObjectsStayUnavailable()
    {
        using var store = new DocumentObjects(Settings(), new TestEnvironment());
        foreach (var state in new[] { "missing", "truncated", "changed" })
        {
            var f = new Original(); // A distinct object per case. Never replace a released original.
            var content = f.Bytes.ToArray();
            if (state == "truncated") content = content[..^1];
            if (state == "changed") content[100] ^= 1;
            if (state != "missing") await store.Put(f.Binding.Address, content, Ct);
            foreach (var action in new[] { MediaAcceptanceAction.Link, MediaAcceptanceAction.Replay })
                Assert.Equal(Failure.Unavailable, (await Assert.ThrowsAsync<ModuleException>(() =>
                    f.Read(store, f.Permit(action), Ct))).Failure);
            if (state != "missing")
                Assert.Equal(content, await store.Get(f.Binding.Address, content.Length, Ct));
        }
    }

    // The only HTTP client in this isolated, single-class process is the loopback S3 client.
    // Trigger at the end of real response headers, before the adapter finishes reading bytes.
    // No request, header, URL, payload or credential is collected.
    private sealed class DuringRead(Action change) : System.Diagnostics.Tracing.EventListener
    {
        private int responses;
        public int Responses => Volatile.Read(ref responses);
        protected override void OnEventSourceCreated(System.Diagnostics.Tracing.EventSource source)
        {
            if (source.Name == "System.Net.Http")
                EnableEvents(source, System.Diagnostics.Tracing.EventLevel.Informational);
        }
        protected override void OnEventWritten(System.Diagnostics.Tracing.EventWrittenEventArgs data)
        {
            if (data.EventName == "ResponseHeadersStop" && Interlocked.Increment(ref responses) == 1)
                change();
        }
    }

    [Fact(Explicit = true)]
    public async Task WithdrawalAndCancellationDuringIo()
    {
        var f = new Original();
        using var store = new DocumentObjects(Settings(), new TestEnvironment());
        var review = f.Permit(MediaAcceptanceAction.Review);
        using (var io = new DuringRead(() => review = review with { Active = false }))
        {
            var stored = await f.Upload(store);
            Assert.Equal(2, io.Responses); // PUT and verification GET.
            Denied(Failure.Forbidden, () => f.Received.ObserveDms(review, Now, f.Ready, stored));
        }
        foreach (var action in new[] { MediaAcceptanceAction.Link, MediaAcceptanceAction.Replay })
        {
            var original = f.Permit(action);
            var current = original;
            using (var io = new DuringRead(() => current = current with { Active = false }))
            {
                var item = await f.Read(store, original, Ct);
                Assert.Equal(1, io.Responses);
                void Finish(MediaAcceptanceAuthority grant)
                {
                    if (action == MediaAcceptanceAction.Link) item.Propose(grant, Now, f.Ready, Ct);
                    else item.Replay(grant, Now, f.Ready, f.Committed, Ct);
                }
                Denied(Failure.Forbidden, () => Finish(current));
                Denied(Failure.Conflict, () => Finish(original));
            }
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            using var cancel = new DuringRead(stop.Cancel);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Read(store, original, stop.Token));
            Assert.Equal(1, cancel.Responses);
            Assert.True(stop.IsCancellationRequested);
        }
        Assert.Equal(f.Bytes, await store.Get(f.Binding.Address, f.Bytes.Length, Ct));
    }
}
