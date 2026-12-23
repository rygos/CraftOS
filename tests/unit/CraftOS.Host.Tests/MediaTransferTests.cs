using System.Text.Json;
using CraftOS.Context;
using CraftOS.Documents;
using CraftOS.Scheduling.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class MediaTransferTests
{
    private const int Block = MediaTransfer.BlockSize;
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);

    // Valid 1x1 grayscale PNG, with optional tEXt padding and precomputed chunk CRCs.
    private static byte[] Png(bool padded = true)
    {
        var header = Convert.FromHexString("89504e470d0a1a0a0000000d49484452000000010000000108000000003a7e9b55");
        var tail = Convert.FromHexString("0000000a49444154789c63a8070000810080d394534a0000000049454e44ae426082");
        if (!padded) return [.. header, .. tail];
        return [.. header, .. Convert.FromHexString("00020000744558744e6f746500"),
            .. Enumerable.Repeat((byte)'a', 131072 - 5), .. Convert.FromHexString("939f202a"), .. tail];
    }

    private static MediaPermit Permit(byte[] source)
    {
        var item = new MobileOrderItem(Guid.NewGuid(), 2, 3, Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "AU-310", Guid.NewGuid());
        var order = new MediaOrder(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), 4, Guid.NewGuid(), item.AllocationRevision, null, item.AssignmentId, item.AssignmentRevision,
            Guid.NewGuid(), Guid.NewGuid(), 5, item.TaskId, item.PackageId, item.OrderId, item.SiteId);
        return new(new(order, Guid.NewGuid(), 1, "png", source.Length, UploadRules.Hash(source)), true, Now.AddHours(1));
    }

    private static void Fails(Failure reason, Action operation) =>
        Assert.Equal(reason, Assert.Throws<ModuleException>(operation).Failure);

    private static MediaTransfer Send(MediaTransfer transfer, MediaPermit permit, Stream staging, int offset,
        byte[] block) => transfer.Receive(permit, Now, staging, new(transfer.Original, offset, block, UploadRules.Hash(block)));

    [Theory]
    [InlineData(0)]
    [InlineData(19)]
    [InlineData(Block)]
    public void RestartWithOnlyLastCheckpointRecoversAnInterruptedWrite(int unacknowledged)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var original = Path.Combine(directory.FullName, "original.png");
            var stage = Path.Combine(directory.FullName, "transfer.part");
            var checkpoint = Path.Combine(directory.FullName, "checkpoint.json");
            var source = Png();
            File.WriteAllBytes(original, source);
            var permit = Permit(source);
            Assert.Equal("d9f6f55a8231357051d6ae0df016475ae3426902bb2d1c8a25aa6e328320f172", permit.Original.Digest);
            using (var target = File.Open(stage, FileMode.CreateNew))
            using (var input = File.OpenRead(original))
            {
                var started = MediaTransfer.Start(permit.Original, permit, Now, target);
                var chunk = new byte[Block];
                input.ReadExactly(chunk);
                var first = Send(started, permit, target, 0, chunk);
                Assert.Equal(Block, first.Offset);
                Assert.False(first.Verify(permit, Now, target));
                File.WriteAllText(checkpoint, JsonSerializer.Serialize(first));
                input.ReadExactly(chunk);
                target.Write(chunk.AsSpan(0, unacknowledged));
            }

            var resumed = JsonSerializer.Deserialize<MediaTransfer>(File.ReadAllText(checkpoint))!;
            using (var target = File.Open(stage, FileMode.Open))
            {
                var bytes = File.ReadAllBytes(original);
                Assert.False(resumed.Verify(permit, Now, target));
                Assert.Equal(resumed, Send(resumed, permit, target, 0, bytes[..Block]));
                var next = Send(resumed, permit, target, Block, bytes[Block..(2 * Block)]);
                Assert.False(next.Verify(permit, Now, target));
                var last = bytes[(2 * Block)..];
                var done = Send(next, permit, target, 2 * Block, last);
                Assert.False(next.Verify(permit, Now, target)); // Even a complete file needs the final checkpoint.
                Assert.Equal(done, Send(next, permit, target, 2 * Block, last));
                Assert.Equal(done, Send(done, permit, target, 2 * Block, last));
                Assert.True(done.Verify(permit, Now, target));
                Assert.Equal(bytes.Length, done.Offset);
                Assert.Equal(permit.Original.Digest, done.PrefixDigest);
                last[0] ^= 1;
                Fails(Failure.Conflict, () => Send(done, permit, target, 2 * Block, last));
                Fails(Failure.Conflict, () => MediaTransfer.Start(permit.Original, permit, Now, target));
            }
            Assert.Equal(source, File.ReadAllBytes(original));
            Assert.Equal(source, File.ReadAllBytes(stage));
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void GapsOverlapsBadBlockDigestsAndDifferentReplaysNeverAdvanceOrOverwrite()
    {
        var bytes = Png();
        var permit = Permit(bytes);
        using var stage = new MemoryStream();
        var start = MediaTransfer.Start(permit.Original, permit, Now, stage);
        var chunk = bytes[..Block];
        Fails(Failure.Conflict, () => Send(start, permit, stage, Block, chunk));
        Fails(Failure.Invalid, () => Send(start, permit, stage, 0, []));
        Fails(Failure.Invalid, () => Send(start, permit, stage, 0, chunk[..^1]));
        Fails(Failure.Invalid, () => Send(start, permit, stage, 0, bytes));
        Fails(Failure.Invalid, () => Send(start, permit, stage, -1, chunk));
        Fails(Failure.Invalid, () => start.Receive(permit, Now, stage, new(permit.Original, 0, chunk, permit.Original.Digest)));
        Assert.Equal(0, stage.Length);
        var first = Send(start, permit, stage, 0, chunk);
        Fails(Failure.Invalid, () => Send(first, permit, stage, 1, chunk));
        var different = bytes[Block..(2 * Block)];
        Fails(Failure.Conflict, () => Send(first, permit, stage, 0, different));
        Assert.Equal(chunk, stage.ToArray());
        stage.WriteByte(0);
        Fails(Failure.Conflict, () => Send(first, permit, stage, Block, different));
        Assert.Equal(Block + 1, stage.Length);
    }

    [Fact]
    public void FreshPermissionAndExactBindingRequiredEvenOnCompletedReplay()
    {
        var bytes = Png(false);
        var permit = Permit(bytes);
        var original = permit.Original;
        var o = original.Order;
        using var stage = new MemoryStream();
        var start = MediaTransfer.Start(original, permit, Now, stage);
        var done = Send(start, permit, stage, 0, bytes);
        var changes = new[] {
            o with { TenantId = Guid.NewGuid() }, o with { CompanyId = Guid.NewGuid() },
            o with { BranchId = Guid.NewGuid() }, o with { UserId = Guid.NewGuid() },
            o with { MembershipId = Guid.NewGuid() }, o with { EmployeeId = Guid.NewGuid() },
            o with { EmployeeRevision = 5 }, o with { AppointmentId = Guid.NewGuid() },
            o with { AllocationRevision = 4 }, o with { TeamId = Guid.NewGuid() },
            o with { AssignmentId = Guid.NewGuid() }, o with { AssignmentRevision = 3 },
            o with { CustomerId = Guid.NewGuid() }, o with { ProjectId = Guid.NewGuid() },
            o with { ProjectRevision = 6 }, o with { TaskId = Guid.NewGuid() },
            o with { PackageId = Guid.NewGuid() }, o with { OrderId = Guid.NewGuid() }, o with { SiteId = Guid.NewGuid() }
        };
        foreach (var other in changes.Select(order => original with { Order = order }).Concat([
            original with { Revision = 2 }, original with { MediaId = Guid.NewGuid() },
            original with { Digest = UploadRules.Hash([]) }, original with { Size = bytes.Length + 1 },
            original with { Format = "jpeg" }]))
        {
            var foreign = permit with { Original = other };
            Fails(Failure.Forbidden, () => done.Verify(foreign, Now, stage));
            Fails(Failure.Forbidden, () => Send(done, foreign, stage, 0, bytes));
            Fails(Failure.Conflict, () => done.Receive(permit, Now, stage, new(other, 0, bytes, original.Digest)));
        }
        var revoked = permit with { Active = false };
        Fails(Failure.Forbidden, () => MediaTransfer.Start(original, revoked, Now, stage));
        Fails(Failure.Forbidden, () => Send(start, revoked, stage, 0, bytes));
        Fails(Failure.Forbidden, () => done.Verify(revoked, Now, stage));
        Assert.True(done.Verify(permit, permit.ExpiresAt.AddTicks(-1), stage));
        Fails(Failure.Forbidden, () => done.Verify(permit, permit.ExpiresAt, stage));
        Fails(Failure.Forbidden, () => done.Receive(permit, permit.ExpiresAt, stage, new(original, 0, bytes, original.Digest)));
        Assert.Equal(bytes, stage.ToArray());
    }

    [Fact]
    public void RevocationStopsResumeAndAnIdenticalPrefixFromAnotherOrderCannotBeAppended()
    {
        var bytes = Png();
        var permit = Permit(bytes);
        using var stage = new MemoryStream();
        var first = Send(MediaTransfer.Start(permit.Original, permit, Now, stage), permit, stage, 0, bytes[..Block]);
        var next = bytes[Block..(2 * Block)];
        var foreign = permit.Original with { Order = permit.Original.Order with { OrderId = Guid.NewGuid() } };
        Fails(Failure.Conflict, () => first.Receive(permit, Now, stage, new(foreign, Block, next, UploadRules.Hash(next))));
        Fails(Failure.Forbidden, () => Send(first, permit with { Active = false }, stage, Block, next));
        Assert.Equal(bytes[..Block], stage.ToArray());
    }

    [Fact]
    public void InvalidDeclarationOrScopeRejectedBeforeStaging()
    {
        var permit = Permit(Png(false));
        var o = permit.Original;
        using var stage = new MemoryStream();
        foreach (var invalid in new[] {
            o with { MediaId = Guid.Empty }, o with { Revision = 0 }, o with { Format = "jpeg" },
            o with { Digest = "abcd" }, o with { Digest = new string('g', 64) },
            o with { Size = 0 }, o with { Size = MediaTransfer.MaximumSize + 1 },
            o with { Order = o.Order with { TeamId = Guid.Empty } },
            o with { Order = o.Order with { OrderId = Guid.Empty } },
            o with { Order = o.Order with { AssignmentRevision = 0 } } })
            Fails(Failure.Invalid, () => MediaTransfer.Start(invalid, permit with { Original = invalid }, Now, stage));
        Assert.Equal(0, stage.Length);
    }

    [Fact]
    public void NoAcknowledgementForBadWholeDigestOrMissingOrMalformedImageData()
    {
        var png = Png(false);
        var changed = png.ToArray();
        changed[45] ^= 1;
        var malformed = png.ToArray();
        malformed[33] = 1;
        foreach (var bytes in new[] { changed, malformed, png[..33].Concat(png[^12..]).ToArray(), new byte[67] })
        {
            var permit = Permit(bytes == changed ? png : bytes);
            using var stage = new MemoryStream();
            var start = MediaTransfer.Start(permit.Original, permit, Now, stage);
            Fails(Failure.Invalid, () => Send(start, permit, stage, 0, bytes));
            Assert.Equal(0, stage.Length);
            Assert.False(start.Verify(permit, Now, stage));
        }
    }

    [Fact]
    public void ChangedPrefixTruncationAndExcessInvalidateSavedProgress()
    {
        var bytes = Png(false);
        var permit = Permit(bytes);
        using var stage = new MemoryStream();
        var done = Send(MediaTransfer.Start(permit.Original, permit, Now, stage), permit, stage, 0, bytes);
        stage.WriteByte(0);
        Fails(Failure.Conflict, () => done.Verify(permit, Now, stage));
        stage.SetLength(bytes.Length);
        stage.Position = 42;
        stage.WriteByte(0);
        Fails(Failure.Conflict, () => done.Verify(permit, Now, stage));
        Fails(Failure.Conflict, () => Send(done, permit, stage, 0, bytes));
        stage.SetLength(bytes.Length - 1);
        Fails(Failure.Conflict, () => done.Verify(permit, Now, stage));
    }
}
