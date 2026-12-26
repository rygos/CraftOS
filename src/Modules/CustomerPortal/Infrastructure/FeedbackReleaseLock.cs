using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace CraftOS.CustomerPortal;

// One lock namespace for the immutable release generation, across all four
// writers. The lock only serializes trusted transactions. It is not authority.
internal static class FeedbackReleaseLock
{
    internal static (int High, int Low) Key(Guid tenant, Guid grant)
    {
        var input = $"craftos.portal.feedback-lock.v1:{tenant:N}:{grant:N}";
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return (BinaryPrimitives.ReadInt32BigEndian(digest), BinaryPrimitives.ReadInt32BigEndian(digest.AsSpan(4)));
    }

    internal static Task Acquire(CustomerPortalDbContext db, Guid tenant, Guid grant, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException();
        var (high, low) = Key(tenant, grant);
        // Separate statement: a ReadCommitted feedback reader must take a
        // new snapshot AFTER waiting. Never take a session lock in the pool.
        return db.Database.ExecuteSqlAsync($"SELECT pg_catalog.pg_advisory_xact_lock({high}, {low})", ct);
    }
}
