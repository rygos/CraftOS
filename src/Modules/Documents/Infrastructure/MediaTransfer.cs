using System.Buffers.Binary;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Documents;

// Snapshot of the resolved mobile assignment. Order numbers and labels are not identities.
internal sealed record MediaOrder(Guid TenantId, Guid CompanyId, Guid BranchId, Guid UserId, Guid MembershipId,
    Guid EmployeeId, long EmployeeRevision, Guid AppointmentId, long AllocationRevision, Guid? TeamId,
    Guid AssignmentId, long AssignmentRevision, Guid CustomerId, Guid ProjectId, long ProjectRevision,
    Guid TaskId, Guid PackageId, Guid OrderId, Guid SiteId)
{
    internal bool Valid => TenantId != Guid.Empty && CompanyId != Guid.Empty && BranchId != Guid.Empty &&
        UserId != Guid.Empty && MembershipId != Guid.Empty && EmployeeId != Guid.Empty && EmployeeRevision > 0 &&
        AppointmentId != Guid.Empty && AllocationRevision > 0 && TeamId != Guid.Empty &&
        AssignmentId != Guid.Empty && AssignmentRevision > 0 && CustomerId != Guid.Empty &&
        ProjectId != Guid.Empty && ProjectRevision > 0 && TaskId != Guid.Empty && PackageId != Guid.Empty &&
        OrderId != Guid.Empty && SiteId != Guid.Empty;
}

internal sealed record MediaOriginal(MediaOrder Order, Guid MediaId, long Revision, string Format, int Size, string Digest);
internal sealed record MediaBlock(MediaOriginal Source, int Offset, ReadOnlyMemory<byte> Content, string Digest);

// Trusted, freshly resolved for each operation. Never persisted with the transfer.
internal sealed record MediaPermit(MediaOriginal Original, bool Active, DateTimeOffset ExpiresAt);

// The receiver owns this checkpoint and an exclusive staging stream per original.
// Persist the returned checkpoint atomically after flushing the bytes, before acknowledging a block.
internal sealed record MediaTransfer(MediaOriginal Original, int Offset, string PrefixDigest)
{
    internal const int BlockSize = 64 * 1024;
    internal const int MaximumSize = 4 * 1024 * 1024;

    internal static MediaTransfer Start(MediaOriginal original, MediaPermit permit, DateTimeOffset now, Stream staging)
    {
        var transfer = new MediaTransfer(original, 0, UploadRules.Hash([]));
        transfer.Check(permit, now);
        if (staging.Length != 0) throw Conflict();
        return transfer;
    }

    // True means transport integrity only. No scan, server receipt or document release.
    internal bool Verify(MediaPermit permit, DateTimeOffset now, Stream staging)
    {
        var bytes = Read(permit, now, staging);
        if (Offset != Original.Size) return false;
        CheckOriginal(bytes);
        return true;
    }

    internal MediaTransfer Receive(MediaPermit permit, DateTimeOffset now, Stream staging, MediaBlock block)
    {
        var bytes = Read(permit, now, staging);
        if (block.Source != Original) throw Conflict();
        var offset = block.Offset;
        if (offset < 0 || offset >= Original.Size || offset % BlockSize != 0 ||
            block.Content.Length != Math.Min(BlockSize, Original.Size - offset)) throw Invalid();
        if (offset > Offset) throw Conflict();
        var incoming = block.Content.ToArray();
        if (UploadRules.Hash(incoming) != block.Digest) throw Invalid();

        // A crash may leave part or all of the next block on disk before the checkpoint advances.
        var stored = Math.Min(incoming.Length, bytes.Length - offset);
        if (!bytes.AsSpan(offset, stored).SequenceEqual(incoming.AsSpan(0, stored))) throw Conflict();
        if (offset < Offset)
        {
            if (Offset == Original.Size) CheckOriginal(bytes);
            return this;
        }

        var next = offset + incoming.Length;
        Array.Resize(ref bytes, next);
        incoming.CopyTo(bytes, offset);
        if (next == Original.Size) CheckOriginal(bytes);
        staging.Position = offset + stored;
        staging.Write(incoming.AsSpan(stored));
        if (staging is FileStream file) file.Flush(flushToDisk: true);
        else staging.Flush();
        var updated = new MediaTransfer(Original, next, UploadRules.Hash(bytes));
        updated.Read(permit, now, staging);
        return updated;
    }

    private void Check(MediaPermit permit, DateTimeOffset now)
    {
        if (permit is not { Active: true } || now >= permit.ExpiresAt || permit.Original != Original)
            throw Forbidden();
        if (Original is not { Order.Valid: true, Revision: > 0, Format: "png", Size: >= 45 and <= MaximumSize,
                Digest.Length: 64 } || Original.MediaId == Guid.Empty ||
            Original.Digest.Any(c => !char.IsAsciiHexDigitLower(c))) throw Invalid();
        if (Offset < 0 || Offset > Original.Size || Offset != Original.Size && Offset % BlockSize != 0)
            throw Conflict();
    }

    private byte[] Read(MediaPermit permit, DateTimeOffset now, Stream staging)
    {
        Check(permit, now);
        var size = staging.Length;
        if (size < Offset || size > Math.Min(Offset + BlockSize, Original.Size)) throw Conflict();
        var bytes = new byte[(int)size];
        staging.Position = 0;
        staging.ReadExactly(bytes);
        if (UploadRules.Hash(bytes.Length == Offset ? bytes : bytes[..Offset]) != PrefixDigest) throw Conflict();
        return bytes;
    }

    private void CheckOriginal(byte[] bytes)
    {
        if (UploadRules.Hash(bytes) != Original.Digest || !UploadRules.Matches(Original.Format, bytes) ||
            !HasImageData(bytes)) throw Invalid();
    }

    // Bound the PNG chunk lengths between the DMS signature/IHDR and IEND. No image decoding here.
    private static bool HasImageData(ReadOnlySpan<byte> bytes)
    {
        if (BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]) == 0 ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]) == 0) return false;
        var chunks = bytes[33..^12];
        var found = false;
        while (chunks.Length >= 12)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(chunks);
            if (length > chunks.Length - 12) return false;
            var type = chunks[4..8];
            if (type.SequenceEqual("IHDR"u8) || type.SequenceEqual("IEND"u8)) return false;
            if (length > 0 && type.SequenceEqual("IDAT"u8)) found = true;
            chunks = chunks[(12 + (int)length)..];
        }
        return chunks.IsEmpty && found;
    }
}
